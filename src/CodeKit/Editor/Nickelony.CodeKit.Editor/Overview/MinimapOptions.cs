using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Sets the scale and the cost bounds of a code minimap.</summary>
/// <remarks>
/// The minimap paints one block for each character of a line, or the shape of the character when
/// <see cref="RenderCharacters"/> is set, and its cost follows the lines of its window and not the document: it paints
/// only the rows that a scroll, an edit or a recolor touched.
/// A document with more than <see cref="MaxColoredLines"/> lines paints every line in <see cref="PlainColor"/>,
/// so a very large document never asks a color source for each line.
/// </remarks>
public sealed record MinimapOptions
{
	private int _lineHeight = 2;
	private int _maxColumns = 120;
	private int _maxColoredLines = 50_000;
	private int _scale = 1;
	private MinimapVisibilityMode _visibility = MinimapVisibilityMode.Automatic;
	private MinimapSideMode _side = MinimapSideMode.Right;
	private MinimapSizeMode _size = MinimapSizeMode.Proportional;
	private MinimapSliderVisibilityMode _sliderVisibility = MinimapSliderVisibilityMode.Always;

	/// <summary>The options a minimap uses when a host sets none.</summary>
	public static MinimapOptions Default { get; } = new();

	/// <summary>
	/// The height of one line of blocks in pixels at scale one, which is two by default; one pixel of it separates the
	/// line from the next. A minimap that renders characters ignores it.
	/// </summary>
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

	/// <summary>
	/// The most characters of a line that the minimap paints; its width in pixels is this count times
	/// <see cref="CellWidth"/>.
	/// </summary>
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
	/// Whether the minimap paints the shape of each character, two pixels by four, instead of a block of one pixel;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The shapes come from one table that is built once and tinted with the color of each token, so the setting costs
	/// no more than the blocks do per painted character. A minimap that renders characters is twice as wide for the same
	/// <see cref="MaxColumns"/> and takes four pixel rows for each line, at scale one.
	/// </remarks>
	public bool RenderCharacters { get; init; }

	/// <summary>
	/// The side of the text that the minimap faces; <see cref="MinimapSideMode.Right"/> (the default) puts the minimap
	/// at the left edge of a ruler that sits at the right of the text.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is no member of the enum.</exception>
	/// <remarks>
	/// The ruler is one control that the host places in a column beside the editor, so the host places it on the side
	/// that it sets here, and the ruler orders its parts so the minimap is next to the text and the strip of marks at the
	/// outer edge.
	/// </remarks>
	public MinimapSideMode Side
	{
		get => _side;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(Side), value, "The side is not defined.");

			_side = value;
		}
	}

	/// <summary>
	/// How much of its height the minimap uses; <see cref="MinimapSizeMode.Proportional"/> (the default) keeps the size of
	/// every line.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is no member of the enum.</exception>
	/// <remarks>
	/// <para>
	/// <see cref="MinimapSizeMode.Fill"/> and <see cref="MinimapSizeMode.Fit"/> show a document taller than the minimap
	/// whole, from its first line to its last, by painting every n-th line for the smallest n that fits, so the window
	/// no longer scrolls and the slider travels the whole height.
	/// </para>
	/// <para>
	/// <see cref="MinimapSizeMode.Fill"/> also stretches the lines of a document shorter than the minimap, by a whole
	/// number of times that is at most four, so a short file does not shrink to a few lines at the top.
	/// </para>
	/// </remarks>
	public MinimapSizeMode Size
	{
		get => _size;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(Size), value, "The size mode is not defined.");

			_size = value;
		}
	}

	/// <summary>
	/// When the minimap shows its slider; <see cref="MinimapSliderVisibilityMode.Always"/> (the default) shows it whenever the
	/// minimap shows.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is no member of the enum.</exception>
	/// <remarks>
	/// <see cref="MinimapSliderVisibilityMode.MouseOver"/> hides the slider until the pointer is over the minimap, and keeps it
	/// while a drag of the minimap runs. The viewport band of the strip is not the slider, and always shows.
	/// </remarks>
	public MinimapSliderVisibilityMode SliderVisibility
	{
		get => _sliderVisibility;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(SliderVisibility), value, "The slider visibility mode is not defined.");

			_sliderVisibility = value;
		}
	}

	/// <summary>
	/// How many times the minimap magnifies its blocks and character cells, from one to three; defaults to <c>1</c>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than one or more than three.</exception>
	/// <remarks>
	/// Each pixel of a block or of a character shape becomes a square of this many pixels, so the minimap is as many
	/// times wider for the same <see cref="MaxColumns"/> and as many times taller for the same lines.
	/// </remarks>
	public int Scale
	{
		get => _scale;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 3);
			_scale = value;
		}
	}

	/// <summary>
	/// The width in pixels of the cell of one character: one pixel for a block and two for a character, times
	/// <see cref="Scale"/>.
	/// </summary>
	public int CellWidth => (RenderCharacters ? MinimapGlyphCache.CellColumns : 1) * Scale;

	/// <summary>
	/// The pixel rows that one line takes: <see cref="LineHeight"/> for blocks and four for characters, times
	/// <see cref="Scale"/>.
	/// </summary>
	public int LinePitch => (RenderCharacters ? MinimapGlyphCache.CellRows : LineHeight) * Scale;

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
