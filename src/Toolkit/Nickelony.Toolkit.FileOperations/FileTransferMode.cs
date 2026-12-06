namespace Nickelony.Toolkit.FileOperations;

/// <summary>What a transfer does with the items it brings into a folder.</summary>
/// <remarks>The set is closed because a transfer either moves the items or copies them.</remarks>
public enum FileTransferMode
{
	/// <summary>Moves the items, so they leave their folders.</summary>
	Move = 0,

	/// <summary>Copies the items, so they stay in their folders.</summary>
	Copy = 1,
}
