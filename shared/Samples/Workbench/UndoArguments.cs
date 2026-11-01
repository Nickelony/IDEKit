using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that undoes the last change of a document.</summary>
/// <param name="Path">The document to change.</param>
internal sealed record UndoArguments(
	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to change the active document.")] string? Path = null
);
