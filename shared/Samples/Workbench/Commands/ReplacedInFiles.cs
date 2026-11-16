namespace Nickelony.Samples;

/// <summary>What the command that replaces in the files answers: how many matches and files it changed.</summary>
/// <param name="FileCount">The number of files the replacement changed.</param>
/// <param name="Replacements">The number of matches that were replaced; 0 leaves every file as it was.</param>
/// <param name="Canceled">Whether the person declined the question, so nothing changed.</param>
internal sealed record ReplacedInFiles(int FileCount, int Replacements, bool Canceled = false);
