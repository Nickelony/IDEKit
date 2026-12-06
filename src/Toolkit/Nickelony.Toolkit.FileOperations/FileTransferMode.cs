namespace Nickelony.Toolkit.FileOperations;

/// <summary>What a transfer does with the items it brings into a folder.</summary>
/// <remarks>
/// The enum can grow as the operations learn another way to bring items into a folder, such as a link, and an existing
/// value keeps its meaning.
/// </remarks>
public enum FileTransferMode
{
	/// <summary>Moves the items, so they leave their folders.</summary>
	Move = 0,

	/// <summary>Copies the items, so they stay in their folders.</summary>
	Copy = 1,
}
