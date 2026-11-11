namespace Nickelony.Samples;

/// <summary>What the person decided about the proposal for one document.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Accepted">The number of hunks the person accepted, which the document now holds.</param>
/// <param name="Rejected">The number of hunks the person rejected.</param>
/// <param name="Pending">The number of hunks that were left undecided when the review closed, which count as rejected.</param>
internal sealed record ReviewedFile(string Path, int Accepted, int Rejected, int Pending);
