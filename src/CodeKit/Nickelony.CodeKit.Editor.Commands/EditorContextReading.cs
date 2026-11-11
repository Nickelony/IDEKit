namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the command that reads the editor context answers.</summary>
/// <param name="Active">The active document, or <see langword="null"/> when none is open.</param>
/// <param name="OpenDocuments">The open documents, with their diagnostics.</param>
internal sealed record EditorContextReading(ActiveEditorReading? Active, IReadOnlyList<OpenDocumentReading> OpenDocuments);
