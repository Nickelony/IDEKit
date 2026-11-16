using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>One replacement of a text in a document that a proposed change carries.</summary>
/// <param name="Path">The document to change.</param>
/// <param name="OldText">The text to find.</param>
/// <param name="NewText">The text that takes its place.</param>
internal sealed record ProposedEdit(
	[property: Description("The full path or URI of a document, or a path relative to the first workspace folder. The document may be open or not.")]
		string Path,

	[property: Description(
		"The exact text to find, with enough of its surroundings to occur once in the document at that point. It must not be empty."
	)]
		string OldText,

	[property: Description("The text that takes its place. Empty deletes the old text.")] string NewText
);
