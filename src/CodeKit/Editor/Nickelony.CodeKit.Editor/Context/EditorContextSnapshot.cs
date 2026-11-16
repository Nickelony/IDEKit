namespace Nickelony.CodeKit.Editor.Context;

/// <summary>What an agent or a tool may read of the editor at one moment.</summary>
/// <param name="Active">
/// The active document, or <see langword="null"/> when none is open or the host does not expose it.
/// </param>
/// <param name="OpenDocuments">
/// The documents the host exposes, in the order it lists them; empty when the options expose none.
/// </param>
public sealed record EditorContextSnapshot(ActiveEditorContext? Active, IReadOnlyList<OpenDocumentContext> OpenDocuments);
