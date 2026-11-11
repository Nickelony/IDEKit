namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>One change of the file system that a plan lists, as data that a test reads and a runner carries out.</summary>
/// <param name="Kind">What the step does.</param>
/// <param name="Path">The path the step creates, moves or copies to, or deletes.</param>
public sealed record FileOperationStep(FileOperationKind Kind, string Path)
{
	/// <summary>The path a move or a copy reads from.</summary>
	public string? SourcePath { get; init; }

	/// <summary>Whether a move or a copy replaces an item at <see cref="Path"/>; such a plan cannot be undone.</summary>
	public bool Overwrite { get; init; }

	/// <summary>Whether a delete removes only an item that holds nothing, as the undo of a creation does.</summary>
	public bool OnlyIfEmpty { get; init; }
}
