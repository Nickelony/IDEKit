namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.
/// </summary>
/// <remarks>
/// <para>
/// The check answers <see cref="UndoReadiness.Obsolete"/> for an item that is gone while no operation runs, and
/// <see cref="UndoReadiness.Blocked"/> for a path that exists, an item that another program uses or a copy that changed,
/// because the user can still put that right.
/// <list type="bullet">
/// <item>
/// <description>
/// The undo of a copy deletes the copy, so it is blocked once the copy differs from what the operation created.
/// </description>
/// </item>
/// <item>
/// <description>
/// The undo of a creation deletes the item, so it is blocked while the item holds something that its step did not leave
/// there.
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
/// All checks of a step run before its first entry does, so a check sees what the other entries of the step left, and
/// they take that back before this one runs. The entry therefore reads the disk once more when its step ends
/// (<see cref="NoteStepEnd"/>): what a created item holds then belongs to the step, and when a path is taken or gone
/// already, only the run can tell. Every run checks again right before its first change.
/// </para>
/// <para>
/// A run that was canceled before its first step ends as a cancellation, one whose first step was refused
/// or failed ends as a refusal, and one that stopped after a step ends as a failure, so the history sets a barrier
/// only when the disk was changed halfway. A first step that failed leaves the disk as it was, except the delete
/// of a folder that fails halfway, which the undo of a copy runs and cannot roll back.
/// </para>
/// </remarks>
internal sealed class FileOperationUndoEntry : IUndoEntry, IDisposable
{
	private readonly FileOperationPlan _forward;

	private readonly FileOperationRunner _runner;
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly IFileTrash? _trash;
	private readonly Action<FileOperationResult> _changed;
	private readonly FileOperationEntryTracker _entries;
	private readonly IEqualityComparer<string> _pathComparer;
	private readonly FileOperationMessages _messages;

	private FileOperationPlan _inverse;
	private Dictionary<string, CreatedItemSnapshot> _copies;
	private Dictionary<string, CreatedItemSnapshot> _created;

	// What a check before the run reads is not what the run will find: the step has not ended, or its other entries change these paths first.
	private bool _isLeftToTheRun = true;

	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		IWritableFileTreeFileSystem fileSystem,
		IFileTrash? trash,
		Action<FileOperationResult> changed,
		FileOperationEntryTracker entries,
		IEqualityComparer<string> pathComparer,
		Dictionary<string, CreatedItemSnapshot> copies,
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
		_entries = entries;
		_pathComparer = pathComparer;
		_copies = copies;
		_created = new Dictionary<string, CreatedItemSnapshot>(pathComparer);
		_messages = messages;

		Places = places;
	}

	public string Description => _forward.Label;

	public string? Author { get; init; }

	public UndoPlaces Places { get; }

	public bool ChecksContent => true;

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(Task.Run(CheckUndoBesideRuns, cancellationToken));

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(Task.Run(CheckRedo, cancellationToken));

	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		RefuseInsideRun();

		_ = await RunAsync(plan: _inverse, whileHeld: null, beforeSteps: () => ThrowUnlessReady(CheckUndo(isInRun: true)), cancellationToken)
			.ConfigureAwait(false);

		AwaitStepEnd();
	}

	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		RefuseInsideRun();

		_ = await RunAsync(plan: _forward, whileHeld: RefreshAfterRedo, beforeSteps: () => ThrowUnlessReady(CheckSteps(_forward.Steps)), cancellationToken)
			.ConfigureAwait(false);

		AwaitStepEnd();
	}

	public void Dispose() => _entries.Remove(this);

	/// <summary>
	/// Notes the state of the disk once the step of the entry was recorded, undone or redone as a whole.
	/// </summary>
	/// <param name="isUndone">Whether the step was undone, so a redo comes next.</param>
	internal void NoteStepEnd(bool isUndone)
	{
		// A file system that cannot answer leaves the decision to the run.
		_isLeftToTheRun = true;

		_created.Clear();

		if (!isUndone)
		{
			foreach (FileOperationStep step in _inverse.Steps)
			{
				if (step.OnlyIfEmpty && CreatedItemSnapshot.CaptureItem(_fileSystem, step.TargetPath) is { } snapshot)
					_created[step.TargetPath] = snapshot;
			}
		}

		_isLeftToTheRun = CheckPaths((isUndone ? _forward : _inverse).Steps).Kind != UndoReadinessKind.Ready;
	}

	private static void ThrowUnlessReady(UndoReadiness readiness)
	{
		if (readiness.Kind != UndoReadinessKind.Ready)
			throw new UndoRefusedException(readiness);
	}

	private void AwaitStepEnd()
	{
		_isLeftToTheRun = true;
		_entries.Add(this);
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
		UndoReadiness readiness = _isLeftToTheRun ? UndoReadiness.Ready : CheckUndo(isInRun: false);

		return _runner.IsRunning && readiness is { Kind: UndoReadinessKind.Obsolete, Reason: { } reason }
			? UndoReadiness.Blocked(reason)
			: readiness;
	}

	// The redo of a completed run refreshes what the entry keeps for its undo, while the service still holds the run.
	private void RefreshAfterRedo(FileOperationResult result)
	{
		if (result.Outcome != FileOperationOutcome.Completed)
			return;

		// The redone copy is a new set of files, so it is captured again; a copy that cannot be read back has no snapshot, and its undo is refused.
		_copies = CreatedItemSnapshot.CaptureCopies(_fileSystem, _forward.Steps) ?? [];

		// The trash gave the redone delete new tokens, and the undo restores from those.
		if (_forward.Steps.Any(step => step.ToTrash) && FileOperationPlanner.CreateInverse(_forward.Label, result.CompletedSteps, _messages) is { } inverse)
			_inverse = inverse;
	}

	// A path that is taken or gone can be put right, and a refused redo has changed nothing, so the history keeps the step.
	private UndoReadiness CheckRedo()
	{
		UndoReadiness readiness = _isLeftToTheRun ? UndoReadiness.Ready : CheckSteps(_forward.Steps);

		return readiness is { Kind: UndoReadinessKind.Obsolete, Reason: { } reason } ? UndoReadiness.Blocked(reason) : readiness;
	}

	// The run in front of this one may have changed what the check of the history read, such as a file that it moved into a copy, so the check is
	// made again once the run is held. The other entries of the step are undone by then, so nothing that is left in an item is theirs.
	private UndoReadiness CheckUndo(bool isInRun)
	{
		UndoReadiness paths = CheckSteps(_inverse.Steps);
		return paths.Kind == UndoReadinessKind.Ready ? CheckContents(isInRun) : paths;
	}

	private UndoReadiness CheckSteps(IReadOnlyList<FileOperationStep> steps)
	{
		UndoReadiness paths = CheckPaths(steps);
		return paths.Kind == UndoReadinessKind.Ready ? CheckHolders(steps) : paths;
	}

	// The steps before one that is refused are done by then, and so are the other entries of the group, so a run asks for all of them first. An
	// item that an earlier step makes is not on the disk yet, and nobody holds it.
	private UndoReadiness CheckHolders(IReadOnlyList<FileOperationStep> steps)
	{
		foreach (FileOperationStep step in steps)
		{
			string? taken = step.Kind switch
			{
				FileOperationStepKind.Delete => step.TargetPath,
				FileOperationStepKind.Move => step.SourcePath,
				_ => null,
			};

			if (taken is not null && _fileSystem.FindHeldItem(taken) is { } held)
				return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.ItemHeldFormat, Path.GetFileName(held)));
		}

		return UndoReadiness.Ready;
	}

	// Each step is checked against the disk as the steps before it leave it, because a step can need what an earlier one makes, such as the
	// temporary name of a rename that only changes the case. Paths that differ in case alone name one entry on a case-insensitive file system.
	private UndoReadiness CheckPaths(IReadOnlyList<FileOperationStep> steps)
	{
		HashSet<string> made = new(_pathComparer);
		HashSet<string> removed = new(_pathComparer);

		bool Exists(string path) =>
			made.Contains(path) || (!removed.Contains(path) && (_fileSystem.FileExists(path) || _fileSystem.DirectoryExists(path)));

		foreach (FileOperationStep step in steps)
		{
			bool takesTargetAway = step.Kind == FileOperationStepKind.Delete;
			string? needed = takesTargetAway ? step.TargetPath : step.SourcePath;

			if (needed is not null && !Exists(needed))
				return UndoReadiness.Obsolete(FileOperationMessages.Format(_messages.ItemGoneFormat, Path.GetFileName(needed)));

			if (step.Kind == FileOperationStepKind.Restore && !IsInTrash(step))
				return UndoReadiness.Obsolete(FileOperationMessages.Format(_messages.GoneFromTrashFormat, Path.GetFileName(step.TargetPath)));

			if (!takesTargetAway && !IsSamePath(needed, step.TargetPath) && Exists(step.TargetPath))
				return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.AlreadyExistsFormat, Path.GetFileName(step.TargetPath)));

			if (!takesTargetAway && Path.GetDirectoryName(step.TargetPath) is { } parent && !Exists(parent))
				return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.FolderGoneFormat, Path.GetFileName(parent)));

			if (needed is not null && step.Kind != FileOperationStepKind.Copy)
			{
				_ = made.Remove(needed);
				_ = removed.Add(needed);
			}

			if (!takesTargetAway)
			{
				_ = removed.Remove(step.TargetPath);
				_ = made.Add(step.TargetPath);
			}
		}

		return UndoReadiness.Ready;
	}

	private bool IsInTrash(FileOperationStep step) => _trash is not null && step.TrashToken is { } token && _trash.CanRestore(token);

	private bool IsSamePath(string? first, string second) => first is not null && _pathComparer.Equals(first, second);

	// A step that deletes what the operation created must not take the work of somebody else with it, nor stop in the middle because of it.
	private UndoReadiness CheckContents(bool isInRun)
	{
		HashSet<string> removed = new(_pathComparer);

		foreach (FileOperationStep step in _inverse.Steps)
		{
			if (step.Kind != FileOperationStepKind.Delete)
				continue;

			if ((step.OnlyIfEmpty ? GetCreationIssue(step.TargetPath, removed, isInRun) : GetCopyIssue(step.TargetPath)) is { } issue)
				return issue;

			_ = removed.Add(step.TargetPath);
		}

		return UndoReadiness.Ready;
	}

	// The undo of a creation deletes only an empty item, so whatever is in it has to be gone by then: the steps before remove it, or it was there when
	// the step of the entry ended, and the other entries of that step take it back.
	private UndoReadiness? GetCreationIssue(string path, HashSet<string> removed, bool isInRun)
	{
		if (!isInRun && (!_created.TryGetValue(path, out CreatedItemSnapshot? left) || left.FindChange(_fileSystem) is null))
			return null;

		try
		{
			bool isFolder = _fileSystem.DirectoryExists(path);

			bool isEmpty = isFolder
				? _fileSystem.ReadDirectory(path).All(entry => removed.Contains(entry.FilePath))
				: _fileSystem.GetFileLength(path) == 0;

			return isEmpty
				? null
				: UndoReadiness.Blocked(
					FileOperationMessages.Format(isFolder ? _messages.FolderNotEmptyFormat : _messages.FileNotEmptyFormat, Path.GetFileName(path))
				);
		}
		catch (Exception exception)
		{
			return UndoReadiness.Blocked(exception.Message);
		}
	}

	// The undo of a copy deletes it, so it needs the snapshot of the copy to show that nobody added to it or edited it.
	private UndoReadiness? GetCopyIssue(string copyPath)
	{
		if (!_copies.TryGetValue(copyPath, out CreatedItemSnapshot? copy))
			return UndoReadiness.Blocked(FileOperationMessages.Format(_messages.CopyUnverifiableFormat, Path.GetFileName(copyPath)));

		return copy.FindChange(_fileSystem) is null
			? null
			: UndoReadiness.Blocked(FileOperationMessages.Format(_messages.CopyChangedFormat, Path.GetFileName(copyPath)));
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
