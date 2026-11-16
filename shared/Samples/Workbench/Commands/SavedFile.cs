namespace Nickelony.Samples;

/// <summary>What the command that saves a document answers: the file it wrote.</summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Version">The version of the document that was written.</param>
internal sealed record SavedFile(string Path, long? Version);
