using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>The arguments of the command that scrolls a line into view.</summary>
/// <param name="Line">The zero-based line to show.</param>
/// <param name="Path">The document to scroll.</param>
internal sealed record RevealLineArguments(
	[property: Description("The zero-based line to scroll into view. The first line of the document is 0.")] int Line,
	[property: Description("The path or URI of the document. Omit it to scroll the active document.")] string? Path = null
);
