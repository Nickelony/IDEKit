using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// The diagnostics that a host holds for one document, with the version of the document they describe.
/// </summary>
/// <param name="DocumentUri">The document the diagnostics belong to.</param>
/// <param name="IsOpen">
/// Whether an editor shows the document, which tells a caller whether the diagnostics follow the unsaved text
/// or the file.
/// </param>
/// <param name="Version">
/// The version of the document text that the diagnostics were computed for, or <see langword="null"/> when the host
/// does not number the document or the document is not open.
/// </param>
/// <param name="Diagnostics">
/// The diagnostics placed by line and character in that text; the commands sort and cut them.
/// </param>
/// <remarks>
/// A caller that edited the document compares <paramref name="Version"/> with the version of its edit:
/// an older one means the analysis of the edit has not finished, so an empty list is not yet an answer.
/// </remarks>
public sealed record DocumentDiagnostics(DocumentUri DocumentUri, bool IsOpen, long? Version, IReadOnlyList<ContextDiagnostic> Diagnostics);
