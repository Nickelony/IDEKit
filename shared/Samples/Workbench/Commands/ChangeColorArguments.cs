using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>
/// The arguments of the command that lists the ways to write a color of a document, or writes one of them.
/// </summary>
/// <param name="Path">The document whose color changes.</param>
/// <param name="Presentation">
/// The zero-based index of the presentation to write, or <see langword="null"/> to list the presentations
/// in the quick pick.
/// </param>
internal sealed record ChangeColorArguments(
	[property: Description(
		"The full path of an open document, its untitled URI, or a path relative to the open folder. Omit it to use the active document."
	)]
		string? Path = null,

	[property: Description(
		"The zero-based index of the presentation to write, in the order the answer lists them. Omit it to open the list in the quick pick instead."
	)]
		int? Presentation = null
);
