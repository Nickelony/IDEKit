namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>What a commit is about to rename, as the question before the rename names it.</summary>
/// <param name="FilePath">The path of the item that is renamed.</param>
/// <param name="NewName">The name the user typed, as the box holds it.</param>
public sealed record FileRenameRequest(string FilePath, string NewName);
