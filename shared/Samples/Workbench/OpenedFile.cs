namespace Nickelony.Samples;

/// <summary>What the command that shows a file in a tab answers: the tab it showed.</summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Title">The title of its tab.</param>
internal sealed record OpenedFile(string Path, string Title);
