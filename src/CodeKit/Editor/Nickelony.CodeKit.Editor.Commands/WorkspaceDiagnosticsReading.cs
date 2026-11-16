namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the query command that reads the diagnostics of the workspace answers.</summary>
/// <param name="TotalFiles">The number of documents that have diagnostics.</param>
/// <param name="TotalDiagnostics">The number of diagnostics of all of them.</param>
/// <param name="Truncated">Whether <paramref name="Files"/> leaves out a diagnostic or a document.</param>
/// <param name="Files">
/// The documents in path order, each with its diagnostics in document order, up to the requested count in all.
/// </param>
internal sealed record WorkspaceDiagnosticsReading(
	int TotalFiles,
	int TotalDiagnostics,
	bool Truncated,
	IReadOnlyList<DocumentDiagnosticsReading> Files
);
