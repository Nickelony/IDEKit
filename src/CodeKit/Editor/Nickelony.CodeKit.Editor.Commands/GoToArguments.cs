using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the command that moves the caret to a position.</summary>
/// <param name="Line">The zero-based line.</param>
/// <param name="Character">The zero-based character in the line.</param>
/// <param name="Path">The document to move in.</param>
internal sealed record GoToArguments(
	[property: Description("The zero-based line to move to. The first line of the document is 0.")] int Line,

	[property: Description("The zero-based character in the line, counted in UTF-16 code units. 0 is the start of the line. Default 0.")]
		int Character = 0,

	[property: Description("The path or URI of the document. Omit it to move in the active document.")] string? Path = null
);
