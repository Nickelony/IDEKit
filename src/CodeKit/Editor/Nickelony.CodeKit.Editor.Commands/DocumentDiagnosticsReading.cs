using Nickelony.CodeKit.Editor.Context;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the query command that reads diagnostics answers for one document.</summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="IsOpen">Whether an editor shows the document.</param>
/// <param name="Version">
/// The version of the document text that the diagnostics were computed for, or <see langword="null"/> when the host
/// does not name one. A version older than the one of the last edit means that the analysis of the edit
/// has not finished.
/// </param>
/// <param name="Total">The number of diagnostics the document has.</param>
/// <param name="Truncated">Whether <paramref name="Diagnostics"/> holds fewer than <paramref name="Total"/>.</param>
/// <param name="Diagnostics">
/// The diagnostics in document order, whose ranges are zero-based and whose ends are exclusive.
/// </param>
internal sealed record DocumentDiagnosticsReading(
	string Path,
	bool IsOpen,
	long? Version,
	int Total,
	bool Truncated,
	IReadOnlyList<DiagnosticContext> Diagnostics
);
