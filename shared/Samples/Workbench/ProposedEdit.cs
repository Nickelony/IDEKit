using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>One replacement of a text in a document that a change proposes.</summary>
/// <param name="Path">The document to change.</param>
/// <param name="OldText">The text to find.</param>
/// <param name="NewText">The text that takes its place.</param>
internal sealed record ProposedEdit(
	[property: Description("The full path of a file, or a path relative to the open folder. The file is opened when no tab shows it.")] string Path,
	[property: Description("The exact text to find, with enough of its surroundings to occur once in the document at that point.")] string OldText,
	[property: Description("The text that takes its place. Empty deletes it.")] string NewText
);
