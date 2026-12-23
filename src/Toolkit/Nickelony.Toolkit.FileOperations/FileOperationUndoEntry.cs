namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.
/// </summary>
/// <remarks>
/// <para>
/// The check answers <see cref="UndoReadiness.Obsolete"/> for an item that is gone while no operation runs, and
/// <see cref="UndoReadiness.Blocked"/> for a path that exists or a copy that changed, because the user can still put that
/// right.
/// <list type="bullet">
/// <item>
/// <description>
/// The undo of a copy deletes the copy, so it is blocked once the copy differs from what the operation created.
/// </description>
/// </item>
/// <item>
/// <description>
/// The undo of a delete into the trash restores the items, so it is obsolete once the trash lost one of them.
/// </description>
/// </item>
/// <item>
/// <description>
/// A redo of that delete moves them to the trash again and takes the tokens it gets as the ones to restore from.
/// </description>
/// </item>
/// </list>
/// </para>
/// <para>
/// A run that was canceled before its first step ends as a cancellation, one whose first step was refused
/// or failed ends as a refusal, and one that stopped after a step ends as a failure, so the history sets a barrier
/// only when the disk was changed halfway. A first step that failed leaves the disk as it was, except the delete
/// of a folder that fails halfway, which the undo of a copy runs and cannot roll back.
/// </para>
/// </remarks>
internal sealed class FileOperationUndoEntry : IUndoEntry
{
	private readonly FileOperationPlan _forward;

	private readonly FileOperationRunner _runner;
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly IFileTrash? _trash;
	private readonly Action<FileOperationResult> _changed;
	private readonly IEqualityComparer<string> _pathComparer;
	private readonly FileOperationMessages _messages;

	private FileOperationPlan _inverse;
	private Dictionary<string, CopySnapshot> _copies;

	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		IWritableFileTreeFileSystem fileSystem,
		IFileTrash? trash,
		Action<FileOperationResult> changed,
		IEqualityComparer<string> pathComparer,
		Dictionary<string, CopySnapshot> copies,
		UndoPlaces places,
		FileOperationMessages messages
	)
	{
		_forward = forward;
		_inverse = inverse;
		_runner = runner;
		_fileSystem = fileSystem;
		_trash = trash;
		_changed = changed;
		_pathComparer = pathComparer;
		_copies = copies;
		_messages = messages;

		Places = places;
	}

	public string Description => _forward.Label;

	public string? Author { get; init; }

	public UndoPlaces Places { get; }

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(Task.Run(CheckUndoBesideRuns, cancellationToken));

	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		RefuseInsideRun();

		_ = await RunAsync(plan: _inverse, whileHeld: null, beforeSteps: CheckUndoAgain, cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		RefuseInsideRun();

		_ = await RunAsync(plan: _forward, whileHeld: RefreshAfterRedo, beforeSteps: null, cancellationToken).ConfigureAwait(false);
	}

	// An undo or a redo that a participant of the same service waits for would wait for the run that waits for it, so the history is told
	// to keep the entry, as it is for any refusal before a change.
	private void RefuseInsideRun()
	{
		if (_runner.IsInsideRun)
			throw new UndoRefusedException(UndoReadiness.Blocked(FileOperationRunner.ReentryMessage));
	}

	// An item that is gone while an operation runs can be gone because of it, and the undo of that operation brings the item back. The history
	// learns of the operation before the run ends, so once no run is in progress, it knows whether a change lies over this one.
	private UndoReadiness CheckUndoBesideRuns()
	{
		UndoReadiness readiness = CheckUndo();

		return _runner.IsRunning && readiness is { Kind: UndoReadinessKind.Obsolete, Reason: { } reason }
			? UndoReadiness.Blocked(reason)
			: readiness;
	}

	// The history checked the undo before it waited for the run in front of it, and that run may have changed what the check read, such as
	// a file that it moved into a copy. The check is made again once the run is held, and the history keeps the undo when that run lies over it.
	private void CheckUndoAgain()
	{
		UndoReadiness readiness = CheckUndo();

		if (readiness.Kind != UndoReadinessKind.Ready)
			throw new UndoRefusedException(readiness);
	}

	// The redo of a completed run refreshes what the entry keeps for its undo, while the service still holds the run.
	private void RefreshAfterRedo(FileOperationResult result)
	{
		if (result.Outcome != FileOperationOutcome.Completed)
			return;

		// The redone copy is a new set of files, so it is captured again; a copy that cannot be read back has no snapshot, and its undo is refused.
		_copies = CopySnapshot.CaptureCopies(_fileSystem, _forward.Steps) ?? [];

		// The trash gave the redone delete new tokens, and the undo restores from those.
		if (_forward.Steps.Any(step => step.ToTrash) && FileOperationPlanner.CreateInverse(_forward.Label, result.CompletedSteps, _messages) is { } inverse)
			_inverse = inverse;
	}

	// Each inverse step is checked against the disk as the steps before it leave it, because a step can need what an earlier one makes, such as the
	// temporary name of a rename that only changes the case. Paths that differ in case alone name one entry on a case-insensitive file system.
	private UndoReadiness CheckUndo()
	{
		HashSet<string> made = new(_pathComparer);
		HashSet<string> removed = new(_pathComparer);

		bool Exists(string path) =>
			made.Contains(path) || (!removed.Contains(path) && (_fileSystem.FileExists(path) || _fileSystem.DirectoryExists(path)));

		foreach (FileOperationStep step in _inverse.Steps)
		{
			if (step.Kind == FileOperationStepKind.Delete)
			{
				if (!Exists(step.TargetPath))
					return UndoReadiness.Obsolete(FileOperationMessages.Format(_messages.ItemGoneFormat, Path.GetFileName(step.TargetPath)));

				if (step.OnlyIfEmpty is false && GetCopyIssue(step.TargetPath) is { } issue)
					return issue;

				_ = made.Remove(step.TargetPath);
				_ = removed.Add(step.TargetPath);

				continue;
			}

			if (step.Kind == FileOperationStepKind.Restore)
			{
				if (GetRestoreIssue(step, Exists) is { } restoreIssue)
					return restoreIssue;

				_ = removed.Remove(step.TargetPath);
				_ = made.Add(step.TargetPath);

				continue;
			}

			if (step is not { Kind: FileOperationStepKind.Move, SourcePath: { } source })
				continue;

			if (!Exists(source))
				return UndoReadiness.Obsolete(FileOperationMessages.Format(_messages.ItemGoneFormat, Path.GetFileName(source)));

			if (!_pathComparer.Equals(source, step.TargetPath) && Exists(step.TargetPath))
				return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.AlreadyExistsFormat, Path.GetFileName(step.TargetPath)));

			_ = made.Remove(source);
			_ = removed.Add(source);
			_ = removed.Remove(step.TargetPath);
			_ = made.Add(step.TargetPath);
		}

		return UndoReadiness.Ready;
	}

	// The undo of a copy deletes it, so it needs the snapshot of the copy to show that nobody added to it or edited it.
	private UndoReadiness? GetCopyIssue(string copyPath)
	{
		if (!_copies.TryGetValue(copyPath, out CopySnapshot? copy))
			return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.CopyUnverifiableFormat, Path.GetFileName(copyPath)));

		return copy.FindChange(_fileSystem) is null
			? null
			: UndoReadiness.Blocked(FileOperationMessages.Format(_messages.CopyChangedFormat, Path.GetFileName(copyPath)));
	}

	// A restore needs the item in the trash, a free path, and the folder above the path.
	private UndoReadiness? GetRestoreIssue(FileOperationStep step, Func<string, bool> exists)
	{
		string name = Path.GetFileName(step.TargetPath);

		if (_trash is null || step.TrashToken is not { } token || !_trash.CanRestore(token))
			return UndoReadiness.Obsolete(FileOperationMessages.Format(_messages.GoneFromTrashFormat, name));

		if (exists(step.TargetPath))
			return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.AlreadyExistsFormat, name));

		return Path.GetDirectoryName(step.TargetPath) is { } parent && !exists(parent)
			? UndoReadiness.Blocked(FileOperationMessages.Format(_messages.FolderGoneFormat, Path.GetFileName(parent)))
			: null;
	}

	private async Task<FileOperationResult> RunAsync(
		FileOperationPlan plan,
		Action<FileOperationResult>? whileHeld,
		Action? beforeSteps,
		CancellationToken cancellationToken
	)
	{
		FileOperationResult result = await _runner.RunAsync(plan, cancellationToken, whileHeld, beforeSteps).ConfigureAwait(false);
		_changed(result);

		return result.Outcome switch
		{
			FileOperationOutcome.Completed => result,
			FileOperationOutcome.Canceled => throw new OperationCanceledException(cancellationToken),

			FileOperationOutcome.Refused or FileOperationOutcome.Failed => throw new UndoRefusedException(
				UndoReadiness.Blocked(result.Message ?? FileOperationMessages.Format(_messages.OperationFailedFormat, plan.Label))
			),

			_ => throw new IOException(result.Message ?? FileOperationMessages.Format(_messages.OperationFailedFormat, plan.Label)),
		};
	}
}
