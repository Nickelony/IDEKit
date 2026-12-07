using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Sets the scale and the cost bounds of a code minimap.</summary>
/// <remarks>
/// The minimap paints one pixel column for each character of a line, and its cost follows
/// the lines of its window and not the document: it paints only the rows that a scroll, an edit or a recolor touched.
/// A document with more than <see cref="MaxColoredLines"/> lines paints every line in <see cref="PlainColor"/>,
/// so a very large document never asks a color source for each line.
/// </remarks>
public sealed record MinimapOptions
{
	private int _lineHeight = 2;
	private int _maxColumns = 120;
	private int _maxColoredLines = 50_000;
	private MinimapVisibilityMode _visibility = MinimapVisibilityMode.Automatic;

	/// <summary>The options a minimap uses when a host sets none.</summary>
	public static MinimapOptions Default { get; } = new();

	/// <summary>The height of one line in pixels; one pixel of it separates the line from the next.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned height is less than two.</exception>
	public int LineHeight
	{
		get => _lineHeight;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 2);
			_lineHeight = value;
		}
	}

	/// <summary>The most characters of a line that the minimap paints, which is also its width in pixels.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned count is less than one.</exception>
	public int MaxColumns
	{
		get => _maxColumns;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxColumns = value;
		}
	}

	/// <summary>
	/// The most lines a document may have for the minimap to ask a color source for the colors of its lines.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned count is negative.</exception>
	public int MaxColoredLines
	{
		get => _maxColoredLines;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxColoredLines = value;
		}
	}

	/// <summary>
	/// Whether the minimap hides in a narrow editor; <see cref="MinimapVisibilityMode.Automatic"/> (the default) hides it,
	/// and <see cref="MinimapVisibilityMode.Always"/> keeps it.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is no member of the enum.</exception>
	/// <remarks>
	/// A minimap takes at most a quarter of the width that the editor and the ruler share. Automatic hides it
	/// when that leaves fewer than 24 pixels of width, and Always keeps those 24 pixels, or what the editor can spare
	/// when it is narrower still.
	/// </remarks>
	public MinimapVisibilityMode Visibility
	{
		get => _visibility;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(Visibility), value, "The visibility mode is not defined.");

			_visibility = value;
		}
	}

	/// <summary>The color of a character that no run covers, and of every character of an uncolored document.</summary>
	public ArgbColor PlainColor { get; init; } = new(A: 160, R: 128, G: 128, B: 128);
}
