namespace Nickelony.Samples;

/// <summary>What the command that closes a tab answers: the tab it closed.</summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Title">The title of its tab.</param>
internal sealed record ClosedFile(string Path, string Title);
