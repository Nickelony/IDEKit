namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// What the person decided about the proposal for one document, as the command that proposes a change reports it.
/// </summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="Version">
/// The version of the text after the accepted hunks, or <see langword="null"/> when the host numbers
/// none or the document is not open.
/// </param>
/// <param name="Accepted">The number of hunks the person accepted, which the document now holds.</param>
/// <param name="Rejected">The number of hunks the person rejected.</param>
/// <param name="Pending">The number of hunks left undecided when the review closed, which count as rejected.</param>
internal sealed record ReviewedDocumentReading(string Path, long? Version, int Accepted, int Rejected, int Pending);
