using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Finds the format that a document has with another text.</summary>
internal static class LineTerminatorStyleOfText
{
	/// <summary>
	/// Gives a format the line terminator style of a text, as a read of the saved text would. A text without a line
	/// terminator has no style of its own, so the format stays as it is.
	/// </summary>
	/// <param name="format">The format of the document.</param>
	/// <param name="text">The text that the document gets.</param>
	internal static TextFileFormat WithStyleOf(this TextFileFormat format, string text) =>
		LineTerminatorDetector.Detect(text) is var style and not LineTerminatorStyle.None ? format with { LineTerminatorStyle = style } : format;
}
