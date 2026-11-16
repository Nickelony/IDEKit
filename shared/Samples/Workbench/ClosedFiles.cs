namespace Nickelony.Samples;

/// <summary>
/// What the commands that close several tabs answer: the tabs they closed, none when the rule chose no tab.
/// </summary>
/// <param name="Files">The tab of each closed file, in the order the tabs closed.</param>
internal sealed record ClosedFiles(IReadOnlyList<ClosedFile> Files);
