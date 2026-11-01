using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that replaces one occurrence of a text in a document.</summary>
/// <param name="OldText">The text to find.</param>
/// <param name="NewText">The text that takes its place.</param>
/// <param name="Path">The document to change.</param>
/// <param name="ExpectedVersion">The version the text was read from.</param>
[Description("Replaces a text of an open document as one undo step and leaves the file unsaved. The text must occur exactly once, so an edit needs no offsets and cannot land on other text.")]
internal sealed record ReplaceTextArguments(
	[property: Description("The exact text to find, with enough of its surroundings to occur once in the document.")] string OldText,
	[property: Description("The text that takes its place. Empty deletes it.")] string NewText,
	[property: Description("The full path of an open document, or a path relative to the open folder. Omit it to change the active document.")] string? Path = null,
	[property: Description("The version from document.read. The command is refused when the document has changed since.")] long? ExpectedVersion = null
);
