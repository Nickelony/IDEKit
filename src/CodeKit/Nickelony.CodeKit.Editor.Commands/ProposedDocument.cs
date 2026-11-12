using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>One document of a proposed change with the text it would have if the person kept every hunk.</summary>
/// <param name="DocumentUri">The document to change.</param>
/// <param name="Text">The proposed text, whose line terminators follow the current text of the document.</param>
public sealed record ProposedDocument(DocumentUri DocumentUri, string Text);
