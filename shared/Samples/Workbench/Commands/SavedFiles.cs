namespace Nickelony.Samples;

/// <summary>What the command that saves every document answers: the files it wrote.</summary>
/// <param name="Paths">The full path of each file, none when no document had unsaved changes.</param>
internal sealed record SavedFiles(IReadOnlyList<string> Paths);
