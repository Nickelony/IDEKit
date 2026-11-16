namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>What a drag is about to move, as the question before the move names it.</summary>
/// <param name="SourcePaths">The items the drag carries.</param>
/// <param name="DestinationFolderPath">The folder that receives them.</param>
/// <remarks>
/// The record compares its list by reference, so two requests are equal when they came from the same drop.
/// </remarks>
public sealed record FileMoveRequest(IReadOnlyList<string> SourcePaths, string DestinationFolderPath);
