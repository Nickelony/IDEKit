namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// One change of the file system that a plan lists, as data that a test reads and a runner carries out.
/// </summary>
/// <param name="Kind">What the step does.</param>
/// <param name="TargetPath">The path the step creates, moves or copies to, restores to, or deletes.</param>
public sealed record FileOperationStep(FileOperationStepKind Kind, string TargetPath)
{
	/// <summary>The path a move or a copy reads from; <see langword="null"/> for a step of another kind.</summary>
	public string? SourcePath { get; init; }

	/// <summary>
	/// Whether a move or a copy replaces an item at <see cref="TargetPath"/>; such a plan cannot be undone.
	/// </summary>
	public bool Overwrite { get; init; }

	/// <summary>
	/// Whether a delete moves the item into the trash, which an undo can restore, instead of removing it for good.
	/// </summary>
	public bool ToTrash { get; init; }

	/// <summary>
	/// The token that the trash gave the item, which a restore takes: set on a delete into the trash once it ran,
	/// and on the restore that undoes it.
	/// </summary>
	public string? TrashToken { get; init; }

	/// <summary>Whether a delete removes only an item that holds nothing, as the undo of a creation does.</summary>
	public bool OnlyIfEmpty { get; init; }

	/// <summary>
	/// What a copy took from its source: set on a copy once it ran, and on the delete that undoes it.
	/// </summary>
	internal CopiedContent? Copied { get; init; }
}
