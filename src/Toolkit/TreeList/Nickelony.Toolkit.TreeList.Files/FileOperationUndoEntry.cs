namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>The undo entry of a file operation: the inverse steps revert it, and the original steps do it again.</summary>
internal sealed class FileOperationUndoEntry : IUndoEntry
{
	private readonly FileOperationPlan _forward;
	private readonly FileOperationPlan _inverse;

	private readonly FileOperationRunner _runner;
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly Action<FileOperationResult> _changed;

	internal FileOperationUndoEntry(
		FileOperationPlan forward,
		FileOperationPlan inverse,
		FileOperationRunner runner,
		IWritableFileTreeFileSystem fileSystem,
		Action<FileOperationResult> changed
	)
	{
		_forward = forward;
		_inverse = inverse;
		_runner = runner;
		_fileSystem = fileSystem;
		_changed = changed;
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

	public Task RedoAsync(CancellationToken cancellationToken) => RunAsync(_forward, cancellationToken);

	private async Task RunAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		FileOperationResult result = await _runner.RunAsync(plan, cancellationToken).ConfigureAwait(false);
		_changed(result);

		if (!result.Succeeded)
			throw new IOException(result.Message ?? $"{plan.Label} failed.");
	}
}
