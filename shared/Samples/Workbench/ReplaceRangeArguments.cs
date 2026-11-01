using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that replaces a range of a document.</summary>
/// <param name="Offset">Where the range starts.</param>
/// <param name="Length">How long the range is.</param>
/// <param name="Text">The text that takes its place.</param>
/// <param name="Path">The document to change.</param>
/// <param name="ExpectedVersion">The version the offsets were read from.</param>
[Description("Replaces a range of an open document as one undo step and leaves the file unsaved. Offsets are zero-based UTF-16 code units, as document.read reports them.")]
internal sealed record ReplaceRangeArguments(
	[property: Description("The offset where the range starts.")] int Offset,
	[property: Description("The length of the range. 0 inserts the text at the offset.")] int Length,
	[property: Description("The text that takes the place of the range. Empty deletes the range.")] string Text,
	[property: Description("The full path of an open document. Omit it to change the active document.")] string? Path = null,
	[property: Description("The version from document.read. The command is refused when the document has changed since, because the offsets would then point at other text.")]
		long? ExpectedVersion = null
);
