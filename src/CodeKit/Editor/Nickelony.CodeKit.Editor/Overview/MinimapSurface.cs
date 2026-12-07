using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>
/// Paints the lines of a window of a document into a pixel buffer that an editor binding shows as a code minimap.
/// </summary>
/// <remarks>
/// <para>
/// The surface holds the rows of the lines in its window. <see cref="ScrollTo"/> moves the window
/// and keeps the rows that both windows share, <see cref="InvalidateLines"/> marks lines whose text
/// or colors changed, and <see cref="Render"/> paints only the lines that are marked. A binding copies the rows
/// that <see cref="TakeDirtyRows"/> reports into its bitmap.
/// </para>
/// <para>
/// A character paints as a block one pixel wide and one pixel shorter than <see cref="MinimapOptions.LineHeight"/>,
/// or, with <see cref="MinimapOptions.RenderCharacters"/>, as its shape in a cell of two pixels by four, with the color
/// of its token at the coverage of each pixel of the shape, and <see cref="MinimapOptions.Scale"/> magnifies both.
/// <see cref="SetLayout"/> lets a window line stand for several document lines, or spaces its lines out. White space
/// paints nothing, a tab counts four columns, and a character past <see cref="MinimapOptions.MaxColumns"/> is left out.
/// A pixel is a <c>uint</c> of the layout <c>0xAARRGGBB</c>, which is a little-endian BGRA32 pixel. The class is not
/// thread-safe.
/// </para>
/// </remarks>
public sealed class MinimapSurface
{
	private const int TabColumns = 4;

	private readonly MinimapOptions _options;

	private uint[] _pixels = [];
	private bool[] _dirtyLines = [];

	private int _dirtyFirstRow = int.MaxValue;
	private int _dirtyLastRow = -1;

	private int _lineStep = 1;
	private int _lineStretch = 1;

	/// <param name="options">The scale and the cost bounds of the minimap.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public MinimapSurface(MinimapOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <summary>
	/// The width of the surface in pixels, which is <see cref="MinimapOptions.MaxColumns"/> cells of
	/// <see cref="MinimapOptions.CellWidth"/> pixels.
	/// </summary>
	public int Width => _options.MaxColumns * _options.CellWidth;

	/// <summary>The height of the surface in pixels.</summary>
	public int Height => WindowLineCount * LinePitch;

	/// <summary>
	/// The pixel rows that one line of the window takes, which is <see cref="MinimapOptions.LinePitch"/> times
	/// <see cref="LineStretch"/>.
	/// </summary>
	public int LinePitch => _options.LinePitch * _lineStretch;

	/// <summary>
	/// The number of lines of the document that one line of the window stands for; the window paints the first line
	/// of each group, so a value above one fits a long document into the window. Defaults to <c>1</c>.
	/// </summary>
	public int LineStep => _lineStep;

	/// <summary>
	/// The number of times that the window spaces its lines out; defaults to <c>1</c>. A line keeps its size and paints at
	/// the top of its slot.
	/// </summary>
	public int LineStretch => _lineStretch;

	/// <summary>Sets how the lines of the document map to the lines of the window.</summary>
	/// <param name="lineStep">How many lines of the document one line of the window stands for, at least one.</param>
	/// <param name="lineStretch">How many times the slot of each line is taller than its line, at least one.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lineStep"/> or <paramref name="lineStretch"/> is less than one.
	/// </exception>
	/// <remarks>
	/// A change marks every line, because the rows move. The window line <c>k</c> shows the line
	/// <see cref="FirstLineIndex"/> plus <c>k</c> times <paramref name="lineStep"/>.
	/// </remarks>
	public void SetLayout(int lineStep, int lineStretch)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(lineStep, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(lineStretch, 1);

		if (lineStep == _lineStep && lineStretch == _lineStretch)
			return;

		_lineStep = lineStep;
		_lineStretch = lineStretch;

		InvalidateAll();

		_dirtyFirstRow = 0;
		_dirtyLastRow = Height - 1;
	}

	/// <summary>The number of lines the window holds.</summary>
	public int WindowLineCount { get; private set; }

	/// <summary>The zero-based index of the first line of the window.</summary>
	public int FirstLineIndex { get; private set; }

	/// <summary>Copies rows of the surface into a buffer, which a binding writes into its bitmap.</summary>
	/// <param name="firstRow">The zero-based index of the first row.</param>
	/// <param name="rowCount">The number of rows.</param>
	/// <param name="destination">
	/// Receives the pixels of the rows from its start, row by row, <see cref="Width"/> pixels each; a binding keeps
	/// one buffer and reuses it, so a scroll step allocates nothing.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">The rows reach outside the surface.</exception>
	/// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than the rows.</exception>
	public void CopyRows(int firstRow, int rowCount, Span<uint> destination)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
		ArgumentOutOfRangeException.ThrowIfNegative(rowCount);

		ArgumentOutOfRangeException.ThrowIfGreaterThan(firstRow + rowCount, Height);

		EnsurePixels();

		_pixels.AsSpan(firstRow * Width, rowCount * Width).CopyTo(destination);
	}

	/// <summary>
	/// The number of line paints since the surface was created, which shows how much a scroll,
	/// an edit or a recolor cost.
	/// </summary>
	internal int PaintedLineCount { get; private set; }

	/// <summary>Returns one pixel of the surface.</summary>
	/// <param name="column">The zero-based column, left to right.</param>
	/// <param name="row">The zero-based row, top to bottom.</param>
	/// <returns>The pixel, which is zero where nothing was painted.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The column or the row lies outside the surface.</exception>
	internal uint GetPixel(int column, int row)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(column);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Width);
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);

		EnsurePixels();

		return _pixels[(row * Width) + column];
	}

	/// <summary>Sets how many lines the window holds, and marks every line of the new window.</summary>
	/// <param name="windowLineCount">The number of lines, at least zero.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="windowLineCount"/> is negative.</exception>
	public void Resize(int windowLineCount)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(windowLineCount);

		if (windowLineCount == WindowLineCount)
			return;

		WindowLineCount = windowLineCount;

		_dirtyLines = new bool[windowLineCount];

		InvalidateAll();
	}

	/// <summary>
	/// Moves the window to start at a line, keeping the painted rows that the old and the new window share.
	/// </summary>
	/// <param name="firstLineIndex">The zero-based index of the first line of the window.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="firstLineIndex"/> is negative.</exception>
	public void ScrollTo(int firstLineIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstLineIndex);

		int delta = firstLineIndex - FirstLineIndex;

		if (delta == 0)
			return;

		FirstLineIndex = firstLineIndex;

		// A window that stands for several lines in each of its lines moves by whole groups, so its rows are painted again.
		if (_lineStep != 1 || Math.Abs(delta) >= WindowLineCount)
		{
			InvalidateAll();
			return;
		}

		EnsurePixels();

		int width = Width;
		int shiftedLines = WindowLineCount - Math.Abs(delta);
		int movedRows = Math.Abs(delta) * LinePitch;
		int keptRows = shiftedLines * LinePitch;

		// A scroll down moves the kept rows up and a scroll up moves them down, and the lines the move leaves behind are the new ones.
		if (delta > 0)
		{
			Array.Copy(
				sourceArray: _pixels,
				sourceIndex: movedRows * width,
				destinationArray: _pixels,
				destinationIndex: 0,
				length: keptRows * width
			);
		}
		else
		{
			Array.Copy(
				sourceArray: _pixels,
				sourceIndex: 0,
				destinationArray: _pixels,
				destinationIndex: movedRows * width,
				length: keptRows * width
			);
		}

		Array.Copy(
			sourceArray: _dirtyLines,
			sourceIndex: Math.Max(delta, 0),
			destinationArray: _dirtyLines,
			destinationIndex: Math.Max(-delta, 0),
			length: shiftedLines
		);

		int firstNewWindowLineIndex = delta > 0 ? WindowLineCount - delta : 0;

		for (int windowLineIndex = firstNewWindowLineIndex; windowLineIndex < firstNewWindowLineIndex + Math.Abs(delta); windowLineIndex++)
			MarkDirty(windowLineIndex);

		// The kept rows moved on screen too, so the bitmap copy covers the whole window.
		_dirtyFirstRow = 0;
		_dirtyLastRow = Height - 1;
	}

	/// <summary>Marks lines whose text or colors changed, so the next <see cref="Render"/> paints them again.</summary>
	/// <param name="firstLineIndex">The zero-based index of the first line.</param>
	/// <param name="lastLineIndex">The zero-based index of the last line; lines outside the window are ignored.</param>
	public void InvalidateLines(int firstLineIndex, int lastLineIndex)
	{
		// The window line k shows the line FirstLineIndex + (k * LineStep), so only a line that is that one repaints it.
		int first = firstLineIndex <= FirstLineIndex ? 0 : (firstLineIndex - FirstLineIndex + _lineStep - 1) / _lineStep;
		int last = lastLineIndex < FirstLineIndex ? -1 : Math.Min(WindowLineCount - 1, (lastLineIndex - FirstLineIndex) / _lineStep);

		for (int windowLineIndex = first; windowLineIndex <= last; windowLineIndex++)
			MarkDirty(windowLineIndex);
	}

	/// <summary>Marks every line of the window.</summary>
	public void InvalidateAll()
	{
		for (int windowLineIndex = 0; windowLineIndex < WindowLineCount; windowLineIndex++)
			MarkDirty(windowLineIndex);
	}

	/// <summary>Paints the marked lines from the text of the document and the colors of a source.</summary>
	/// <param name="documentLineCount">The number of lines of the document.</param>
	/// <param name="getLineText">
	/// Returns the text of a line, without its line terminator, from its zero-based index.
	/// </param>
	/// <param name="colors">
	/// The colors of the lines, or <see langword="null"/> to paint every line in the plain color.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="getLineText"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A line past the end of the document paints nothing. A document with more lines
	/// than <see cref="MinimapOptions.MaxColoredLines"/> ignores <paramref name="colors"/>.
	/// </remarks>
	public void Render(int documentLineCount, Func<int, string> getLineText, ILineColorSource? colors)
	{
		ArgumentNullException.ThrowIfNull(getLineText);

		ILineColorSource? usableColors = documentLineCount > _options.MaxColoredLines ? null : colors;

		EnsurePixels();

		for (int windowLineIndex = 0; windowLineIndex < WindowLineCount; windowLineIndex++)
		{
			if (!_dirtyLines[windowLineIndex])
				continue;

			_dirtyLines[windowLineIndex] = false;

			PaintLine(documentLineCount, getLineText, colors: usableColors, lineIndex: FirstLineIndex + (windowLineIndex * _lineStep), windowLineIndex);
		}
	}

	/// <summary>Reports the pixel rows that changed since the last call, and forgets them.</summary>
	/// <returns>The first row and the number of rows, or <see langword="null"/> when nothing changed.</returns>
	public (int FirstRow, int RowCount)? TakeDirtyRows()
	{
		if (_dirtyLastRow < _dirtyFirstRow)
			return null;

		(int FirstRow, int RowCount) rows = (_dirtyFirstRow, _dirtyLastRow - _dirtyFirstRow + 1);

		_dirtyFirstRow = int.MaxValue;
		_dirtyLastRow = -1;

		return rows;
	}

	private void MarkDirty(int windowLineIndex)
	{
		_dirtyLines[windowLineIndex] = true;

		_dirtyFirstRow = Math.Min(_dirtyFirstRow, windowLineIndex * LinePitch);
		_dirtyLastRow = Math.Max(_dirtyLastRow, ((windowLineIndex + 1) * LinePitch) - 1);
	}

	private void PaintLine(int documentLineCount, Func<int, string> getLineText, ILineColorSource? colors, int lineIndex, int windowLineIndex)
	{
		int linePitch = LinePitch;
		int firstRow = windowLineIndex * linePitch;

		Array.Clear(_pixels, firstRow * Width, linePitch * Width);

		if (lineIndex >= documentLineCount)
			return;

		PaintedLineCount++;

		string text = getLineText(lineIndex);
		IReadOnlyList<LineColorRun>? runs = colors?.GetLineColors(lineIndex);

		uint plain = ToPixel(_options.PlainColor);

		int maxColumns = _options.MaxColumns;
		int runIndex = 0;
		int column = 0;

		for (int index = 0; index < text.Length && column < maxColumns; index++)
		{
			char character = text[index];

			if (character == '\t')
			{
				column += TabColumns;
				continue;
			}

			if (!char.IsWhiteSpace(character))
			{
				uint pixel = plain;

				if (runs is not null)
				{
					while (runIndex < runs.Count && runs[runIndex].Range.EndOffset <= index)
						runIndex++;

					if (runIndex < runs.Count && runs[runIndex].Range.Offset <= index)
						pixel = ToPixel(runs[runIndex].Color);
				}

				PaintCharacter(character, pixel, x: column * _options.CellWidth, firstRow);
			}

			column++;
		}
	}

	// The pixels follow the window and the layout, which a change of either marks every line for, so the buffer is allocated once
	// before the first paint or read that needs it, and not once for each change.
	private void EnsurePixels()
	{
		if (_pixels.Length != Width * Height)
			_pixels = new uint[Width * Height];
	}

	// A block is one column of the line less its gap row, and a character is the coverage of its cell, which tints the color of
	// the token. Both keep their size when the lines are stretched: the line paints at the top of its slot and the rest of the
	// slot stays empty, so a stretch spaces the lines out and never smears a glyph.
	private void PaintCharacter(char character, uint pixel, int x, int firstRow)
	{
		int scale = _options.Scale;
		int width = Width;

		if (!_options.RenderCharacters)
		{
			// The gap row of a block is as tall as a pixel of the scale.
			int blockRows = _options.LinePitch - scale;

			for (int row = 0; row < blockRows; row++)
			{
				for (int dx = 0; dx < scale; dx++)
					_pixels[((firstRow + row) * width) + x + dx] = pixel;
			}

			return;
		}

		ReadOnlySpan<byte> cell = MinimapGlyphCache.GetCell(character);

		for (int row = 0; row < MinimapGlyphCache.CellRows; row++)
		{
			for (int column = 0; column < MinimapGlyphCache.CellColumns; column++)
			{
				byte coverage = cell[(row * MinimapGlyphCache.CellColumns) + column];

				if (coverage == 0)
					continue;

				uint tinted = WithCoverage(pixel, coverage);

				// A pixel of the shape is a square of the scale.
				for (int dy = 0; dy < scale; dy++)
				{
					for (int dx = 0; dx < scale; dx++)
						_pixels[((firstRow + (row * scale) + dy) * width) + x + (column * scale) + dx] = tinted;
				}
			}
		}
	}

	private static uint WithCoverage(uint pixel, byte coverage)
	{
		uint alpha = (((pixel >> 24) * coverage) + 127u) / 255u;

		return (pixel & 0x00FFFFFFu) | (alpha << 24);
	}

	private static uint ToPixel(ArgbColor color) => ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
}
