using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the command that selects a range.</summary>
/// <param name="StartLine">The zero-based line where the selection starts.</param>
/// <param name="StartCharacter">The zero-based character in the start line.</param>
/// <param name="EndLine">The zero-based line where the selection ends.</param>
/// <param name="EndCharacter">The zero-based character in the end line, exclusive.</param>
/// <param name="Path">The document to select in.</param>
internal sealed record SelectRangeArguments(
	[property: Description("The zero-based line where the selection starts.")] int StartLine,
	[property: Description("The zero-based character in the start line, counted in UTF-16 code units.")] int StartCharacter,
	[property: Description("The zero-based line where the selection ends.")] int EndLine,

	[property: Description("The zero-based character in the end line, counted in UTF-16 code units. The end of a range is exclusive.")]
		int EndCharacter,

	[property: Description("The path or URI of the document. Omit it to select in the active document.")] string? Path = null
);
