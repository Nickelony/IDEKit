using Nickelony.CodeKit.Editor.Context;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>One open document as the command that reads the editor context reports it.</summary>
/// <param name="Path">The local path of the document, or its URI when it is not a file.</param>
/// <param name="Version">
/// The version of the text of the document, or <see langword="null"/> when the host numbers none.
/// </param>
/// <param name="LanguageId">The language of the document, or <see langword="null"/> when the host names none.</param>
/// <param name="IsActive">Whether the document is the one the user works in.</param>
/// <param name="IsDirty">Whether the document has unsaved changes.</param>
/// <param name="DiagnosticCount">
/// The number of diagnostics of the document, <see langword="null"/> when the context did not collect them, and
/// <c>0</c> only for a collected, clean document; <paramref name="Diagnostics"/> may hold fewer.
/// </param>
/// <param name="Diagnostics">
/// The diagnostics in document order, whose ranges are zero-based and whose ends are exclusive.
/// </param>
internal sealed record OpenDocumentReading(
	string Path,
	long? Version,
	string? LanguageId,
	bool IsActive,
	bool IsDirty,
	int? DiagnosticCount,
	IReadOnlyList<ContextDiagnostic> Diagnostics
);
