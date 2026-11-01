using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that undoes the last change of a document.</summary>
/// <param name="Path">The document to change.</param>
[Description("Undoes the last change of an open document. One command run is one undo step, and the file stays unsaved.")]
internal sealed record UndoArguments(
	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to change the active document.")] string? Path = null
);
