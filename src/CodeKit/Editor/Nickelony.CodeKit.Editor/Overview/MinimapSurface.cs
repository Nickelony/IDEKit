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
/// The pixels are device pixels. A cell is <see cref="MinimapOptions.Scale"/> device-independent pixels wide and a line
/// is <see cref="MinimapOptions.LinePitch"/> tall, times the <see cref="DeviceScale"/> that the binding reads from its
/// element, so the bitmap shows at its size in device-independent pixels with one pixel of it for each device pixel.
/// The edge of a column is the floor of its index times that size in device pixels, so fractional cells
/// tile with no gap and no overlap, except that a cell narrower than one pixel takes the pixel that it starts in and
/// shares it with the next one.
/// </para>
/// <para>
/// The edge of a line is measured from the document line, not from the top of the window: the top of the window line
/// <c>k</c> is the floor of <c>(FirstLineIndex + k)</c> times the slot height in device pixels, less the same for
/// <see cref="FirstLineIndex"/>. A line therefore keeps its height in pixel rows wherever the window stands, a scroll
/// is one block copy of the kept rows plus the paint of the new lines, and the height of the surface does not depend
/// on the first line. A line is never shorter than one device pixel, so a device scale below one still gives every
/// line a row of its own.
/// </para>
/// <para>
/// A character paints as a block as wide as its cell and one device pixel shorter than its line, or, with
/// <see cref="MinimapOptions.RenderCharacters"/>, as its shape resampled into the cell, with the color of its token at
/// the coverage of each pixel of the shape. The width and the line height are the same in both modes.
/// <see cref="SetLayout"/> lets a window line stand for several document lines, or spaces its lines out. White space
/// paints nothing, a tab counts four columns, and a character past <see cref="MinimapOptions.MaxColumns"/> is left out.
/// A pixel is a <c>uint</c> of the layout <c>0xAARRGGBB</c>, which is a little-endian BGRA32 pixel. The class is not
/// thread-safe.
/// </para>
/// </remarks>
public sealed class MinimapSurface
{
	private const int TabColumns = 4;

	// A point that lies this little under a pixel edge counts as on it, so a product of two decimals that falls a hair short of a whole number still
	// lands on its pixel, in the edges of a column or a line and in the line that a point maps to alike.
	private const double EdgeTolerance = 1e-6;

	// Two widths of cell by two heights of cell.
	private const int GlyphTableSlots = 4;

	private readonly MinimapOptions _options;

	// The resampled shapes for each size of cell in pixels, which a change of the device scale discards. The edges are floors, so a cell is one of two
	// widths, the whole part of its size and one more, and one of two heights alike: the tables of those at most four sizes sit in an array that the
	// offsets of the width and the height index, and a character costs no lookup in a dictionary.
	private readonly byte[]?[] _glyphTables = new byte[]?[GlyphTableSlots];

	private uint[] _pixels = [];
	private bool[] _dirtyLines = [];

	private int _dirtyFirstRow = int.MaxValue;
	private int _dirtyLastRow = -1;

	private int _lineStep = 1;
	private int _lineStretch = 1;

	private double _deviceScale = 1.0;
	private double _cellPixels;
	private double _linePixels;

	private int _width;

	private int _glyphBaseWidth = 1;
	private int _glyphBaseRows = 1;

	/// <param name="options">The scale and the cost bounds of the minimap.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public MinimapSurface(MinimapOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		_options = options;

		UpdateGeometry();
	}

	/// <summary>
	/// The width of the surface in pixels, which is <see cref="MinimapOptions.Width"/> times <see cref="DeviceScale"/>
	/// rounded to a whole pixel, and at least one.
	/// </summary>
	public int Width => _width;

	/// <summary>
	/// The height of the surface in pixels, which is zero for a window with no line and otherwise the number of window
	/// lines times the height of a slot in device pixels, rounded up; a product a hair above a whole number counts as that
	/// number, as it does in the edges of the lines.
	/// </summary>
	/// <remarks>
	/// The height does not depend on <see cref="FirstLineIndex"/>, so a scroll never reallocates the pixels or the bitmap
	/// of a binding. The bottom edge of the last line is the floor of that product or one row more, according to the
	/// first line, so a window whose slots add up to a fractional number of rows keeps a spare row for the first lines
	/// that need it, and the row stays empty for the others.
	/// </remarks>
	public int Height => WindowLineCount == 0 ? 0 : (int)Math.Ceiling((WindowLineCount * SlotPixels) - EdgeTolerance);

	/// <summary>
	/// The number of device pixels of the element that shows the surface for each device-independent pixel; defaults to
	/// <c>1.0</c>.
	/// </summary>
	public double DeviceScale => _deviceScale;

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

	/// <summary>
	/// Sets how many device pixels the element that shows the surface has for each device-independent pixel.
	/// </summary>
	/// <param name="deviceScale">The factor, a finite number above zero, such as <c>1.25</c> at 125 percent.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="deviceScale"/> is not a finite number above zero.
	/// </exception>
	/// <remarks>
	/// A change marks every line, because the pixels and the rows move, and discards the resampled shapes of the old
	/// scale. The same value changes nothing. A device scale below one is valid, and a line is then still one pixel row
	/// tall at the least, so a line is never left with no row of its own and a repaint of one line leaves no stale row.
	/// </remarks>
	public void SetDeviceScale(double deviceScale)
	{
		if (!double.IsFinite(deviceScale) || deviceScale <= 0.0)
			throw new ArgumentOutOfRangeException(nameof(deviceScale), deviceScale, "The device scale is a finite number above zero.");

		if (deviceScale == _deviceScale)
			return;

		_deviceScale = deviceScale;

		UpdateGeometry();
		ClearPixels();
		InvalidateAll();

		_dirtyFirstRow = 0;
		_dirtyLastRow = Height - 1;
	}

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

		ClearPixels();
		InvalidateAll();

		_dirtyFirstRow = 0;
		_dirtyLastRow = Height - 1;
	}

	/// <summary>The number of lines the window holds.</summary>
	public int WindowLineCount { get; private set; }

	/// <summary>The zero-based index of the first line of the window.</summary>
	public int FirstLineIndex { get; private set; }

	/// <summary>Returns the line of the document whose slot holds a point, so that a click finds its line.</summary>
	/// <param name="y">
	/// The distance from the top of the surface in device-independent pixels. A point above the surface is on the
	/// first line of the window and a point below it is on the last.
	/// </param>
	/// <returns>
	/// The zero-based index of the line of the document that the window line under the point shows, which is
	/// <see cref="FirstLineIndex"/> plus the index of the window line times <see cref="LineStep"/>, and
	/// <see cref="FirstLineIndex"/> when the window holds no line. The index may lie past the last line of a short
	/// document, so the caller clamps it to the number of lines of the document.
	/// </returns>
	/// <remarks>
	/// The point maps through the pixel rows that the surface paints, not through the ideal height of a line, so the
	/// top of a painted line maps to that line at any device scale.
	/// </remarks>
	public int GetLineIndexAt(double y)
	{
		if (WindowLineCount == 0 || !(y > 0.0))
			return FirstLineIndex;

		double row = (y * _deviceScale) + EdgeTolerance;

		if (row >= Height)
			return FirstLineIndex + ((WindowLineCount - 1) * _lineStep);

		int pixelRow = (int)row;
		int index = Math.Clamp((int)(row / SlotPixels), 0, WindowLineCount - 1);

		// The estimate is within a line or two of the answer, because the edges are floors of multiples of the slot size.
		while (index > 0 && GetRowTop(index) > pixelRow)
			index--;

		while (index < WindowLineCount - 1 && GetRowTop(index + 1) <= pixelRow)
			index++;

		return FirstLineIndex + (index * _lineStep);
	}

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

	/// <summary>Returns the first pixel column of a character column of the minimap.</summary>
	/// <param name="column">The zero-based column, from zero to <see cref="MinimapOptions.MaxColumns"/>.</param>
	/// <returns>
	/// The floor of the column times the cell width in device pixels; the span of a column ends where the next begins.
	/// </returns>
	internal int GetColumnLeft(int column) => Floor(column * _cellPixels);

	/// <summary>Returns the first pixel row of the slot of a window line.</summary>
	/// <param name="windowLineIndex">The zero-based window line, from zero to <see cref="WindowLineCount"/>.</param>
	/// <returns>
	/// The floor of the slot index of the line in the document times the slot height in device pixels, less the same
	/// for the first line of the window; a slot ends where the next begins.
	/// </returns>
	internal int GetRowTop(int windowLineIndex) => GetRowTop(FirstLineIndex, windowLineIndex);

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
	/// <remarks>
	/// A scroll copies the rows of the kept lines in one block and paints only the lines that come in, at any scale
	/// and device scale, because a line keeps its height wherever the window stands. A window that stands for several
	/// lines in each of its lines paints every line again.
	/// </remarks>
	public void ScrollTo(int firstLineIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(firstLineIndex);

		int delta = firstLineIndex - FirstLineIndex;

		if (delta == 0)
			return;

		int oldFirstLineIndex = FirstLineIndex;

		FirstLineIndex = firstLineIndex;

		EnsurePixels();

		// A window that stands for several lines in each of its lines moves by whole groups, so its rows are painted again.
		if (_lineStep != 1 || Math.Abs(delta) >= WindowLineCount)
			InvalidateAll();
		else
			ScrollWindow(oldFirstLineIndex, delta);

		// The rows below the last slot may hold the rows of a line of the old window, and the kept rows moved on screen too, so the bitmap copy
		// covers the whole window.
		int bottom = GetRowTop(WindowLineCount);

		Array.Clear(_pixels, bottom * Width, (Height - bottom) * Width);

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

	private static int Floor(double value) => (int)Math.Floor(value + EdgeTolerance);

	private static uint WithCoverage(uint pixel, byte coverage)
	{
		uint alpha = (((pixel >> 24) * coverage) + 127u) / 255u;

		return (pixel & 0x00FFFFFFu) | (alpha << 24);
	}

	private static uint ToPixel(ArgbColor color) => ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;

	// The height of a slot in device pixels, which a line never undercuts: a line one pixel tall at the least keeps a slot at one pixel row or more,
	// so a window line owns a row of its own at a device scale below one too.
	private double SlotPixels => _lineStretch * _linePixels;

	// The sizes in device pixels follow the options and the device scale, which a change of the scale marks every line for.
	private void UpdateGeometry()
	{
		_cellPixels = _options.Scale * _deviceScale;
		_linePixels = Math.Max(1.0, _options.LinePitch * _deviceScale);
		_width = Math.Max(1, (int)Math.Round(_options.Width * _deviceScale, MidpointRounding.AwayFromZero));

		_glyphBaseWidth = Math.Max(1, (int)Math.Floor(_cellPixels));
		_glyphBaseRows = Math.Max(1, (int)Math.Floor(_linePixels));

		Array.Clear(_glyphTables);
	}

	// The first pixel row of a window line when the window starts at a line: the edge of the slot in the document, less the edge of the first line,
	// so that a line has the same rows wherever the window stands.
	private int GetRowTop(int firstLineIndex, int windowLineIndex) => Floor((firstLineIndex + windowLineIndex) * SlotPixels) - Floor(firstLineIndex * SlotPixels);

	// The rows that the line of a slot paints, which a stretch leaves the rest of the slot below.
	private int GetLineRows(int windowLineIndex)
	{
		double slotTop = (FirstLineIndex + windowLineIndex) * SlotPixels;

		return Math.Max(1, Floor(slotTop + _linePixels) - Floor(slotTop));
	}

	private void MarkDirty(int windowLineIndex)
	{
		_dirtyLines[windowLineIndex] = true;

		_dirtyFirstRow = Math.Min(_dirtyFirstRow, GetRowTop(windowLineIndex));
		_dirtyLastRow = Math.Max(_dirtyLastRow, GetRowTop(windowLineIndex + 1) - 1);
	}

	private void ClearPixels() => Array.Clear(_pixels);

	// A scroll down moves the kept rows up and a scroll up moves them down, by the same number of rows for every kept line, because the rows of a
	// line are the same in both windows: the lines that stay are one block of rows, whose bounds are the edges of its first and its last slot.
	// The lines that come in are marked, and Array.Copy handles the overlap of the two blocks.
	private void ScrollWindow(int oldFirstLineIndex, int delta)
	{
		int keptLines = WindowLineCount - Math.Abs(delta);
		int oldFirstKept = Math.Max(delta, 0);
		int newFirstKept = Math.Max(-delta, 0);

		Array.Copy(
			sourceArray: _dirtyLines,
			sourceIndex: oldFirstKept,
			destinationArray: _dirtyLines,
			destinationIndex: newFirstKept,
			length: keptLines
		);

		int oldTop = GetRowTop(oldFirstLineIndex, oldFirstKept);
		int oldBottom = GetRowTop(oldFirstLineIndex, oldFirstKept + keptLines);

		Array.Copy(
			sourceArray: _pixels,
			sourceIndex: oldTop * Width,
			destinationArray: _pixels,
			destinationIndex: GetRowTop(newFirstKept) * Width,
			length: (oldBottom - oldTop) * Width
		);

		int firstNewWindowLineIndex = delta > 0 ? keptLines : 0;

		for (int windowLineIndex = firstNewWindowLineIndex; windowLineIndex < firstNewWindowLineIndex + Math.Abs(delta); windowLineIndex++)
			MarkDirty(windowLineIndex);
	}

	private void PaintLine(int documentLineCount, Func<int, string> getLineText, ILineColorSource? colors, int lineIndex, int windowLineIndex)
	{
		int top = GetRowTop(windowLineIndex);

		Array.Clear(_pixels, top * Width, (GetRowTop(windowLineIndex + 1) - top) * Width);

		if (lineIndex >= documentLineCount)
			return;

		PaintedLineCount++;

		string text = getLineText(lineIndex);
		IReadOnlyList<LineColorRun>? runs = colors?.GetLineColors(lineIndex);

		uint plain = ToPixel(_options.PlainColor);

		int rows = Math.Min(GetLineRows(windowLineIndex), Height - top);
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

				PaintCharacter(character, pixel, column, top, rows);
			}

			column++;
		}
	}

	// The pixels follow the window, the layout and the device scale, which a change of any marks every line for, so the buffer is allocated once
	// before the first paint or read that needs it, and not once for each change.
	private void EnsurePixels()
	{
		if (_pixels.Length != Width * Height)
			_pixels = new uint[Width * Height];
	}

	// A block is the cell of the column less the gap row of one device pixel, and a character is the coverage of its resampled cell, which tints the
	// color of the token. Both keep their size when the lines are stretched: the line paints at the top of its slot and the rest of the slot stays
	// empty, so a stretch spaces the lines out and never smears a glyph.
	private void PaintCharacter(char character, uint pixel, int column, int top, int rows)
	{
		int width = Width;
		int left = GetColumnLeft(column);

		// A cell narrower than one pixel takes the pixel that it starts in, and the cell past the surface takes none.
		if (left >= width)
			return;

		int right = Math.Min(width, Math.Max(GetColumnLeft(column + 1), left + 1));

		if (!_options.RenderCharacters)
		{
			// The gap row of a block is one device pixel, and a line one pixel tall paints the block with no gap.
			int blockRows = Math.Max(1, rows - 1);

			for (int row = 0; row < blockRows; row++)
				_pixels.AsSpan(((top + row) * width) + left, right - left).Fill(pixel);

			return;
		}

		int cellWidth = right - left;
		byte[] table = GetGlyphTable(cellWidth, rows);
		int cell = MinimapGlyphCache.GetShapeIndex(character) * cellWidth * rows;

		for (int row = 0; row < rows; row++)
		{
			for (int dx = 0; dx < cellWidth; dx++)
			{
				byte coverage = table[cell + (row * cellWidth) + dx];

				if (coverage != 0)
					_pixels[((top + row) * width) + left + dx] = WithCoverage(pixel, coverage);
			}
		}
	}

	private byte[] GetGlyphTable(int cellWidth, int cellHeight)
	{
		int widthOffset = cellWidth - _glyphBaseWidth;
		int heightOffset = cellHeight - _glyphBaseRows;

		// The edges are floors, so a cell is the whole part of its size or one more. A cell that a surface edge cut short is outside that, and
		// takes a table of its own that is not kept.
		if (widthOffset is < 0 or > 1 || heightOffset is < 0 or > 1)
			return MinimapGlyphCache.BuildTable(cellWidth, cellHeight);

		int slot = (widthOffset * 2) + heightOffset;

		return _glyphTables[slot] ??= MinimapGlyphCache.BuildTable(cellWidth, cellHeight);
	}
}
