using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Sets how a code minimap looks, how it uses its height, when it shows, and its cost bounds.</summary>
/// <remarks>
/// The minimap paints one block for each character of a line, or the shape of the character when
/// <see cref="RenderCharacters"/> is set, and its cost follows the lines of its window and not the document: it paints
/// only the rows that a scroll, an edit or a recolor touched.
/// Its size is the same with and without characters: a character takes <see cref="Scale"/> device-independent pixels
/// of width and a line takes <see cref="LinePitch"/> of height, so <see cref="Width"/> follows only
/// <see cref="MaxColumns"/> and the scale.
/// A document with more than <see cref="MaxColoredLines"/> lines paints every line in <see cref="PlainColor"/>,
/// so a very large document never asks a color source for each line.
/// </remarks>
public sealed record MinimapOptions
{
	private const double MinScale = 0.5;
	private const double MaxScale = 3.0;

	private int _lineHeight = 2;
	private int _maxColumns = 120;
	private int _maxColoredLines = 50_000;
	private double _scale = 1.0;
	private MinimapVisibilityMode _visibility = MinimapVisibilityMode.Automatic;
	private MinimapSizeMode _size = MinimapSizeMode.Proportional;
	private MinimapSliderVisibilityMode _sliderVisibility = MinimapSliderVisibilityMode.Always;

	/// <summary>The options a minimap uses when a host sets none.</summary>
	public static MinimapOptions Default { get; } = new();

	/// <summary>
	/// The height of one line in device-independent pixels at scale one; defaults to <c>2</c>. A block leaves one
	/// device pixel of it as the gap to the next line, and a character shape is resampled into the whole height.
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
	/// The most characters of a line that the minimap paints; its width in device-independent pixels is this count
	/// times <see cref="Scale"/>. Defaults to <c>120</c>.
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
	/// Whether the minimap paints the shape of each character instead of a block; defaults to
	/// <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The shapes come from one table of cells two pixels wide and four tall, which the minimap resamples once into the
	/// cell that <see cref="Scale"/> and the device give, with the coverage of the area that each pixel spans, and
	/// tints with the color of each token. The setting changes neither the width nor the line height of the minimap.
	/// </para>
	/// <para>
	/// A shape reads as a letter from about scale two, where the cell is the table cell itself with the default
	/// <see cref="LineHeight"/>, and as a textured block below it.
	/// </para>
	/// </remarks>
	public bool RenderCharacters { get; init; }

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
	/// <see cref="MinimapSizeMode.Fill"/> also spaces out the lines of a document shorter than the minimap, so that each
	/// line takes a slot a whole number of times taller than a line, at most four times; the lines keep their size and
	/// paint at the top of their slots, so a short file does not shrink to a few lines at the top and no glyph stretches.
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
	/// The width of the cell of one character in device-independent pixels, from <c>0.5</c> to <c>3</c> including both;
	/// defaults to <c>1.0</c>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is not a finite number from 0.5 to 3.
	/// </exception>
	/// <remarks>
	/// Any value in range is valid, so a host picks its own steps. The height of a line is <see cref="LineHeight"/>
	/// times the scale, so the minimap is as many times wider for the same <see cref="MaxColumns"/> and as many times
	/// taller for the same lines. A cell narrower than one device pixel shares its pixel with the next cell.
	/// </remarks>
	public double Scale
	{
		get => _scale;
		init
		{
			if (!double.IsFinite(value) || value < MinScale || value > MaxScale)
				throw new ArgumentOutOfRangeException(nameof(Scale), value, "The scale is a finite number from 0.5 to 3.");

			_scale = value;
		}
	}

	/// <summary>
	/// The width of the minimap in device-independent pixels, which is <see cref="MaxColumns"/> times
	/// <see cref="Scale"/> whether or not <see cref="RenderCharacters"/> is set.
	/// </summary>
	public double Width => MaxColumns * Scale;

	/// <summary>
	/// The height of one line of the minimap in device-independent pixels, which is <see cref="LineHeight"/> times
	/// <see cref="Scale"/> whether or not <see cref="RenderCharacters"/> is set.
	/// </summary>
	public double LinePitch => LineHeight * Scale;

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
