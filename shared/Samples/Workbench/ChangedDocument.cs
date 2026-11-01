namespace Nickelony.Samples;

/// <summary>What a command that edits a document answers: the document after the change.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Version">The version of the document after the change, which a later edit can expect.</param>
/// <param name="TextLength">The length of the text after the change, in UTF-16 code units.</param>
internal sealed record ChangedDocument(string Path, long? Version, int TextLength);
