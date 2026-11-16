namespace Nickelony.Toolkit.FileOperations;

/// <summary>An item that a move or a copy would put where another item already is.</summary>
/// <param name="SourcePath">The item that moves or copies.</param>
/// <param name="DestinationPath">The path that is taken.</param>
/// <param name="DestinationIsDirectory">Whether the item at <paramref name="DestinationPath"/> is a folder.</param>
public sealed record FileConflict(string SourcePath, string DestinationPath, bool DestinationIsDirectory);
