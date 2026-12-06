namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Provides the colors of the characters of each line, which a code minimap paints.</summary>
/// <remarks>
/// A syntax highlighter implements it over its tokens, so the minimap shows the colors of every line
/// and not only the lines on screen. <see cref="LineColorsChanged"/> may be raised on any thread, so a subscriber
/// that touches thread-affine state marshals to its own thread.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface ILineColorSource
{
	/// <summary>Raised after the colors of some lines changed, for example because a tokenizer reached them.</summary>
	event EventHandler<LineColorsChangedEventArgs>? LineColorsChanged;

	/// <summary>Returns the colored runs of a line, in column order.</summary>
	/// <param name="lineIndex">The zero-based index of the line.</param>
	/// <returns>
	/// The runs, or <see langword="null"/> when the source has no colors for the line yet, so the minimap paints
	/// it in its plain color.
	/// </returns>
	/// <remarks>
	/// A character outside every run takes the plain color of the minimap.
	/// </remarks>
	IReadOnlyList<LineColorRun>? GetLineColors(int lineIndex);
}
