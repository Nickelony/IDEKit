namespace Nickelony.Samples;

/// <summary>
/// What the command that replaces every match answers: how many matches it replaced and the document after the change.
/// </summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Replacements">The number of matches that were replaced; 0 leaves the text as it was.</param>
/// <param name="Version">The version of the document after the change, which a later edit can expect.</param>
/// <param name="TextLength">The length of the text after the change, in UTF-16 code units.</param>
internal sealed record ReplacedText(string Path, int Replacements, long? Version, int TextLength);
