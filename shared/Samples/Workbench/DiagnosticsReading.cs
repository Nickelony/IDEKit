namespace Nickelony.Samples;

/// <summary>What the query command that reads diagnostics answers: the problems the editor shows for a document now.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Total">The number of diagnostics the document has.</param>
/// <param name="Truncated">Whether <paramref name="Diagnostics"/> holds fewer than <paramref name="Total"/>.</param>
/// <param name="Diagnostics">The diagnostics in document order, cut to the requested count.</param>
internal sealed record DiagnosticsReading(string Path, int Total, bool Truncated, IReadOnlyList<DiagnosticReading> Diagnostics);
