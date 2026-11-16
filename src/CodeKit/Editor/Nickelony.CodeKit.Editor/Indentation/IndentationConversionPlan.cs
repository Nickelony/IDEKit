using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// The edits of a conversion of indentation, with the lines it left alone and the block that made it stop.
/// </summary>
/// <param name="Edits">
/// One edit per line whose leading whitespace changes, in line order, or an empty list when the conversion is refused.
/// </param>
/// <param name="KeptLineCount">
/// The number of literal lines whose leading whitespace the conversion would have changed and left as it is.
/// </param>
/// <param name="BlockAtRiskLineNumber">
/// The one-based number of the first line whose block the conversion could change, which refuses the conversion,
/// or <see langword="null"/> when nothing stands in the way.
/// </param>
public sealed record IndentationConversionPlan(IReadOnlyList<TextIncrementalEdit> Edits, int KeptLineCount, int? BlockAtRiskLineNumber = null)
{
	/// <summary>
	/// Indicates whether the conversion is refused, so <see cref="Edits"/> is empty and the text keeps its indentation.
	/// </summary>
	public bool IsRefused => BlockAtRiskLineNumber is not null;
}
