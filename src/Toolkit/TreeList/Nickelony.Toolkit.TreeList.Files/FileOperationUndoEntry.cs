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

	private Dictionary<string, CopyFingerprint> _copies;

	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		IWritableFileTreeFileSystem fileSystem,
		Action<FileOperationResult> changed,
		Dictionary<string, CopyFingerprint> copies
	)
	{
		_forward = forward;
		_inverse = inverse;
		_runner = runner;
		_fileSystem = fileSystem;
		_changed = changed;
		_copies = copies;
	}

	public string Label => _forward.Label;

	public bool CanUndo(out string? reason)
	{
		foreach (FileOperationStep step in _inverse.Steps)
		{
			bool exists = _fileSystem.FileExists(step.Path) || _fileSystem.DirectoryExists(step.Path);
			bool sourceExists = step.SourcePath is not null && (_fileSystem.FileExists(step.SourcePath) || _fileSystem.DirectoryExists(step.SourcePath));

			if (step.Kind == FileOperationKind.Delete && !exists)
			{
				reason = $"\"{Path.GetFileName(step.Path)}\" is gone.";
				return false;
			}

			if (step is { Kind: FileOperationKind.Delete, OnlyIfEmpty: false })
			{
				if (!_copies.TryGetValue(step.Path, out CopyFingerprint? copy))
				{
					reason = $"\"{Path.GetFileName(step.Path)}\" cannot be checked for changes since it was copied.";
					return false;
				}

				if (copy.FindChange(_fileSystem) is not null)
				{
					reason = $"\"{Path.GetFileName(step.Path)}\" changed after it was copied.";
					return false;
				}
			}

			if (step.Kind == FileOperationKind.Move && (!sourceExists || exists))
			{
				reason = $"\"{Path.GetFileName(step.SourcePath ?? step.Path)}\" is gone or its place is taken.";
				return false;
			}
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

	private async Task RunAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		FileOperationResult result = await _runner.RunAsync(plan, cancellationToken).ConfigureAwait(false);
		_changed(result);

		if (!result.Succeeded)
			throw new IOException(result.Message ?? $"{plan.Label} failed.");
	}
}
