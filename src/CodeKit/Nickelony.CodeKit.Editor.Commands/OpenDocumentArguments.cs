using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the command that shows a document.</summary>
/// <param name="Path">The document to show.</param>
internal sealed record OpenDocumentArguments(
	[property: Description("The path or URI of the document. A relative path starts at the first workspace folder.")] string Path
);
