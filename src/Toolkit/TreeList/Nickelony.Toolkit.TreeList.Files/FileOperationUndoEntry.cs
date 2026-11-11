namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.</summary>
/// <remarks>
/// The undo of a copy deletes the copy, so it is refused once the copy differs from what the operation created.
/// </remarks>
internal sealed class FileOperationUndoEntry : IUndoEntry
{
	private readonly FileOperationPlan _forward;
	private readonly FileOperationPlan _inverse;

	private readonly FileOperationRunner _runner;
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly Action<FileOperationResult> _changed;
	private readonly IEqualityComparer<string> _pathComparer;

	private Dictionary<string, CopyFingerprint> _copies;

	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		IWritableFileTreeFileSystem fileSystem,
		Action<FileOperationResult> changed,
		IEqualityComparer<string> pathComparer,
		Dictionary<string, CopyFingerprint> copies
	)
	{
		_forward = forward;
		_inverse = inverse;
		_runner = runner;
		_fileSystem = fileSystem;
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

	public Task UndoAsync(CancellationToken cancellationToken) => RunAsync(_inverse, cancellationToken);

	public async Task RedoAsync(CancellationToken cancellationToken)
	{
		await RunAsync(_forward, cancellationToken).ConfigureAwait(false);

		// The redone copy is a new set of files, so it is fingerprinted again; a copy that cannot be read back has no fingerprint, and its undo is refused.
		_copies = CopyFingerprint.CaptureCopies(_fileSystem, _forward.Steps) ?? [];
	}

	// The undo of a copy deletes it, so it needs the fingerprint of the copy to show that nobody added to it or edited it.
	private string? GetCopyProblem(string copyPath)
	{
		if (!_copies.TryGetValue(copyPath, out CopyFingerprint? copy))
			return $"\"{Path.GetFileName(copyPath)}\" cannot be checked for changes since it was copied.";

		return copy.FindChange(_fileSystem) is null ? null : $"\"{Path.GetFileName(copyPath)}\" changed after it was copied.";
	}

	private async Task RunAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		FileOperationResult result = await _runner.RunAsync(plan, cancellationToken).ConfigureAwait(false);
		_changed(result);

		if (!result.Succeeded)
			throw new IOException(result.Message ?? $"{plan.Label} failed.");
	}
}
