using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>One document the host has open, with the diagnostics the editor shows for it.</summary>
/// <param name="DocumentUri">The URI the host opened the document with.</param>
/// <param name="LanguageId">The language of the document, or <see langword="null"/> when the host names none.</param>
/// <param name="IsActive">Whether the document is the one the person works in.</param>
/// <param name="IsDirty">Whether the document has changes that are not saved to its file.</param>
/// <param name="Diagnostics">
/// The diagnostics of the document in document order,
/// at most <see cref="EditorContextOptions.MaxDiagnosticsPerDocument"/> of them; empty when the options expose
/// none or the host has no diagnostics source.
/// </param>
/// <param name="DiagnosticCount">
/// The number of diagnostics before the cut, which is <c>0</c> when the options expose none.
/// </param>
public sealed record OpenDocumentContext(
	DocumentUri DocumentUri,
	string? LanguageId,
	bool IsActive,
	bool IsDirty,
	IReadOnlyList<DiagnosticContext> Diagnostics,
	int DiagnosticCount
);
