namespace Nickelony.Toolkit.FileOperations;

/// <summary>What a file operation did.</summary>
/// <param name="Outcome">How the operation ended.</param>
/// <param name="CompletedSteps">The steps that ran, in order.</param>
/// <param name="ChangedFolderPaths">The folders whose content changed, which a file tree reloads.</param>
public sealed record FileOperationResult(
	FileOperationOutcome Outcome,
	IReadOnlyList<FileOperationStep> CompletedSteps,
	IReadOnlyList<string> ChangedFolderPaths
)
{
	/// <summary>
	/// Why the operation did not complete, or a warning of the plan; <see langword="null"/> when nothing went wrong.
	/// </summary>
	public string? Message { get; init; }

	/// <summary>The paths the operation brought into existence, which a file tree selects.</summary>
	public IReadOnlyList<string> CreatedPaths { get; init; } = [];

	/// <summary>Whether every step ran.</summary>
	public bool Succeeded => Outcome == FileOperationOutcome.Completed;
}
