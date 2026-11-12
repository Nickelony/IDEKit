namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.</summary>
/// <remarks>
/// The undo of a copy deletes the copy, so it is refused once the copy differs from what the operation created. The undo of a delete into the trash
/// restores the items, so it is refused once the trash lost one of them; a redo of that delete moves them to the trash again and takes the tokens
/// it gets as the ones to restore from.
/// </remarks>
internal sealed class FileOperationUndoEntry : IUndoEntry
{
	private readonly FileOperationPlan _forward;

	private readonly FileOperationRunner _runner;
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly IFileTrash? _trash;
	private readonly Action<FileOperationResult> _changed;
	private readonly IEqualityComparer<string> _pathComparer;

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
		Dictionary<string, CopySnapshot> copies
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
	}

	public string Label => _forward.Label;

	// Each inverse step is checked against the disk as the steps before it leave it, because a step can need what an earlier one makes, such as the
	// temporary name of a rename that only changes the case. Paths that differ in case alone name one entry on a case-insensitive file system.
	public bool CanUndo(out string? reason)
	{
		HashSet<string> made = new(_pathComparer);
		HashSet<string> removed = new(_pathComparer);

		bool Exists(string path) =>
			made.Contains(path) || (!removed.Contains(path) && (_fileSystem.FileExists(path) || _fileSystem.DirectoryExists(path)));

		foreach (FileOperationStep step in _inverse.Steps)
		{
			if (step.Kind == FileOperationKind.Delete)
			{
				if (!Exists(step.Path))
				{
					reason = $"\"{Path.GetFileName(step.Path)}\" is gone.";
					return false;
				}

				if (step.OnlyIfEmpty is false && GetCopyProblem(step.Path) is { } problem)
				{
					reason = problem;
					return false;
				}

				_ = made.Remove(step.Path);
				_ = removed.Add(step.Path);

				continue;
			}

			if (step.Kind == FileOperationKind.Restore)
			{
				if (GetRestoreProblem(step, Exists) is { } restoreProblem)
				{
					reason = restoreProblem;
					return false;
				}

				_ = removed.Remove(step.Path);
				_ = made.Add(step.Path);

				continue;
			}

			if (step is not { Kind: FileOperationKind.Move, SourcePath: { } source })
				continue;

			if (!Exists(source))
			{
				reason = $"\"{Path.GetFileName(source)}\" is gone.";
				return false;
			}

			if (!_pathComparer.Equals(source, step.Path) && Exists(step.Path))
			{
				reason = $"\"{Path.GetFileName(step.Path)}\" already exists.";
				return false;
			}

			_ = made.Remove(source);
			_ = removed.Add(source);
			_ = removed.Remove(step.Path);
			_ = made.Add(step.Path);
		}

		reason = null;
		return true;
	}

	public async Task UndoAsync(CancellationToken cancellationToken) => _ = await RunAsync(_inverse, cancellationToken).ConfigureAwait(false);

	public async Task RedoAsync(CancellationToken cancellationToken)
	{
		FileOperationResult result = await RunAsync(_forward, cancellationToken).ConfigureAwait(false);

		// The redone copy is a new set of files, so it is captured again; a copy that cannot be read back has no snapshot, and its undo is refused.
		_copies = CopySnapshot.CaptureCopies(_fileSystem, _forward.Steps) ?? [];

		// The trash gave the redone delete new tokens, and the undo restores from those.
		if (_forward.Steps.Any(step => step.ToTrash) && FileOperationPlanner.CreateInverse(_forward.Label, result.CompletedSteps) is { } inverse)
			_inverse = inverse;
	}

	// The undo of a copy deletes it, so it needs the snapshot of the copy to show that nobody added to it or edited it.
	private string? GetCopyProblem(string copyPath)
	{
		if (!_copies.TryGetValue(copyPath, out CopySnapshot? copy))
			return $"\"{Path.GetFileName(copyPath)}\" cannot be checked for changes since it was copied.";

		return copy.FindChange(_fileSystem) is null ? null : $"\"{Path.GetFileName(copyPath)}\" changed after it was copied.";
	}

	// A restore needs the item in the trash, a free path, and the folder above the path.
	private string? GetRestoreProblem(FileOperationStep step, Func<string, bool> exists)
	{
		string name = Path.GetFileName(step.Path);

		if (_trash is null || step.TrashToken is not { } token || !_trash.CanRestore(token))
			return $"\"{name}\" is gone from the trash.";

		if (exists(step.Path))
			return $"\"{name}\" already exists.";

		return Path.GetDirectoryName(step.Path) is { } parent && !exists(parent) ? $"The folder \"{Path.GetFileName(parent)}\" is gone." : null;
	}

	private async Task<FileOperationResult> RunAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		FileOperationResult result = await _runner.RunAsync(plan, cancellationToken).ConfigureAwait(false);
		_changed(result);

		return result.Succeeded ? result : throw new IOException(result.Message ?? $"{plan.Label} failed.");
	}
}
