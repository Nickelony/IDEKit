using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>One document the host has open, with the diagnostics the editor shows for it.</summary>
/// <param name="DocumentUri">The URI the host opened the document with.</param>
/// <param name="LanguageId">The language of the document, or <see langword="null"/> when the host names none.</param>
/// <param name="IsActive">Whether the document is the one the user works in.</param>
/// <param name="IsDirty">
/// Whether the document has unsaved changes; <see langword="false"/> also for a document whose host does not track it,
/// so a clean value is no proof that the document is saved.
/// </param>
/// <param name="Diagnostics">
/// The diagnostics of the document in document order,
/// at most <see cref="EditorContextOptions.MaxDiagnosticsPerDocument"/> of them; empty when the options expose
/// none or the host has no diagnostics source, which <paramref name="DiagnosticCount"/> tells apart from a clean document.
/// </param>
/// <param name="DiagnosticCount">
/// The number of diagnostics before the cut, or <see langword="null"/> when the snapshot did not collect diagnostics
/// (<see cref="EditorContextOptions.IncludeOpenDocuments"/> or <see cref="EditorContextOptions.IncludeDiagnostics"/>
/// is off, or the service has no <see cref="IContextDiagnosticsSource"/>); <c>0</c> only for a collected, clean document.
/// </param>
public sealed record OpenDocumentContext(
	DocumentUri DocumentUri,
	string? LanguageId,
	bool IsActive,
	bool IsDirty,
	IReadOnlyList<ContextDiagnostic> Diagnostics,
	int? DiagnosticCount
);
