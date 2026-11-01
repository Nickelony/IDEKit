using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that selects a range of a document.</summary>
/// <param name="Offset">Where the selection starts.</param>
/// <param name="Length">How long the selection is.</param>
/// <param name="Path">The document to select in.</param>
[Description("Selects a range of an open document and leaves the caret at its end. Offsets are zero-based UTF-16 code units, as document.read reports them.")]
internal sealed record SetSelectionArguments(
	[property: Description("The offset where the selection starts.")] int Offset,
	[property: Description("The length of the selection. 0 only moves the caret.")] int Length = 0,
	[property: Description("The full path of an open document. Omit it to select in the active document.")] string? Path = null
);
