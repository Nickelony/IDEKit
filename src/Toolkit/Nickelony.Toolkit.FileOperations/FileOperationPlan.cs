namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// What a file operation will do, decided without touching the disk: its steps, or the reason it cannot be done.
/// </summary>
/// <param name="Label">
/// The text of the operation, such as "Move 3 items", for the undo history and a confirmation.
/// </param>
/// <param name="Steps">The steps in the order they run, so a folder is created before the items in it.</param>
public sealed record FileOperationPlan(string Label, IReadOnlyList<FileOperationStep> Steps)
{
	/// <summary>
	/// The issue that stops the plan, or a warning to show; the plan has no steps when this is an error.
	/// </summary>
	public FileOperationIssue? Issue { get; init; }

	/// <summary>The paths that the operation brings into existence, which a file tree selects and reveals.</summary>
	public IReadOnlyList<string> CreatedPaths { get; init; } = [];

	/// <summary>
	/// Whether the steps can be undone; a delete for good and a move or a copy that replaces an item cannot, while a
	/// delete into a trash can.
	/// </summary>
	public bool IsReversible { get; init; } = true;

	/// <summary>Whether the plan has nothing to do.</summary>
	public bool IsEmpty => Steps.Count == 0;

	/// <summary>Whether the plan cannot be carried out.</summary>
	public bool IsRefused => Issue is { Severity: FileOperationSeverity.Error };
}
