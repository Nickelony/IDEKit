namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>
/// The shapes of the characters that a minimap paints when it renders characters, as two columns by four rows of
/// coverage for each character.
/// </summary>
/// <remarks>
/// <para>
/// The shapes are one table of the printable ASCII characters, designed for the cell that the minimap paints, so the
/// minimap depends on no engine, no font of the editor and no theme: it tints a shape with the color of its token when
/// it paints. A character outside ASCII has the shape of a number sign, which reads as dense text.
/// </para>
/// <para>The class is thread-safe, because the table never changes after its first use.</para>
/// </remarks>
internal static class MinimapGlyphCache
{
	/// <summary>The number of columns of the cell of a character.</summary>
	internal const int CellColumns = 2;

	/// <summary>The number of rows of the cell of a character.</summary>
	internal const int CellRows = 4;

	private const int FirstCharacter = 0x20;
	private const int LastCharacter = 0x7E;
	private const int CellSize = CellColumns * CellRows;
	private const int FullLevel = 9;

	// The design rule of the shapes. A cell is four rows of two columns, and a shape is eight digits, each a level from 0 (empty) to 9
	// (full), row by row from the top, left before right. The baseline lies between the third and the fourth row.
	// Capitals, digits and the ascenders of b, d, f, h, k, l and t use the top three rows, a letter of the height of x uses
	// the middle two, and the tails of g, j, p, q and y, the comma, the underscore and the bar use the fourth, so a line
	// without a tail leaves its last row empty and two lines never touch. A stroke that is one pixel wide in the editor is
	// a heavy level on one column or a middle level on both, a bowl or an arch is a full top with lighter sides, and a dot,
	// a comma or a quote is light. The shapes tell letters apart by their density and their side more than by their outline,
	// which is all that two columns can show.
	private static readonly string[] s_shapes =
	[
		"00000000", // 0x20
		"66663300", // 0x21
		"99330000", // 0x22
		"69996900", // 0x23
		"36966903", // 0x24
		"96366900", // 0x25
		"69969600", // 0x26
		"66000000", // 0x27
		"63966300", // 0x28
		"36693600", // 0x29
		"00993600", // 0x2A
		"00669900", // 0x2B
		"00003663", // 0x2C
		"00666600", // 0x2D
		"00005500", // 0x2E
		"09369000", // 0x2F
		"99699900", // 0x30
		"36369900", // 0x31
		"99369600", // 0x32
		"96669600", // 0x33
		"69990600", // 0x34
		"99966900", // 0x35
		"69969900", // 0x36
		"99066000", // 0x37
		"99669900", // 0x38
		"99799600", // 0x39
		"00660033", // 0x3A
		"00660063", // 0x3B
		"06630600", // 0x3C
		"00777700", // 0x3D
		"60366000", // 0x3E
		"69063600", // 0x3F
		"99999603", // 0x40
		"69999600", // 0x41
		"99969600", // 0x42
		"69906900", // 0x43
		"96699600", // 0x44
		"99969900", // 0x45
		"99969000", // 0x46
		"69909900", // 0x47
		"96999600", // 0x48
		"99559900", // 0x49
		"09069600", // 0x4A
		"96769600", // 0x4B
		"90909900", // 0x4C
		"99999600", // 0x4D
		"99699600", // 0x4E
		"69966900", // 0x4F
		"99999000", // 0x50
		"69966903", // 0x51
		"99996600", // 0x52
		"69669600", // 0x53
		"99363600", // 0x54
		"96969900", // 0x55
		"96963600", // 0x56
		"96999900", // 0x57
		"96369600", // 0x58
		"96363600", // 0x59
		"99639900", // 0x5A
		"96909600", // 0x5B
		"90360900", // 0x5C
		"69096900", // 0x5D
		"36630000", // 0x5E
		"00000099", // 0x5F
		"63000000", // 0x60
		"00999600", // 0x61
		"90999600", // 0x62
		"00966900", // 0x63
		"09699900", // 0x64
		"00996900", // 0x65
		"36966000", // 0x66
		"00996996", // 0x67
		"90969600", // 0x68
		"66363600", // 0x69
		"03060663", // 0x6A
		"90966900", // 0x6B
		"63636300", // 0x6C
		"00999900", // 0x6D
		"00969600", // 0x6E
		"00799700", // 0x6F
		"00999690", // 0x70
		"00969909", // 0x71
		"00969000", // 0x72
		"00699600", // 0x73
		"60966000", // 0x74
		"00969900", // 0x75
		"00963600", // 0x76
		"00699900", // 0x77
		"00696900", // 0x78
		"00966963", // 0x79
		"00996600", // 0x7A
		"36963600", // 0x7B
		"66666666", // 0x7C
		"63696300", // 0x7D
		"00366300", // 0x7E
	];

	private static readonly byte[] s_cells = BuildCells();

	/// <summary>The number of shapes in the table, which is one for each printable ASCII character.</summary>
	internal static int ShapeCount => s_shapes.Length;

	/// <summary>Returns the coverage of the cell of a character.</summary>
	/// <param name="character">The character; a character outside the printable ASCII range has the shape of a number sign.</param>
	/// <returns>
	/// Eight bytes, row by row with <see cref="CellColumns"/> columns each, that run from zero for no coverage to 255 for
	/// full coverage.
	/// </returns>
	internal static ReadOnlySpan<byte> GetCell(char character) => s_cells.AsSpan(GetShapeIndex(character) * CellSize, CellSize);

	/// <summary>Returns the position of the shape of a character in the table.</summary>
	/// <param name="character">The character; a character outside the printable ASCII range has the shape of a number sign.</param>
	/// <returns>The zero-based index, from zero for the space.</returns>
	internal static int GetShapeIndex(char character) =>
		character is >= (char)FirstCharacter and <= (char)LastCharacter ? character - FirstCharacter : '#' - FirstCharacter;

	/// <summary>Resamples every shape into a cell of another size, with the coverage of the area that each pixel spans.</summary>
	/// <param name="width">The width of the new cell in pixels, at least one.</param>
	/// <param name="height">The height of the new cell in pixels, at least one.</param>
	/// <returns>
	/// The cells of <see cref="ShapeCount"/> shapes in table order, each <paramref name="width"/> by <paramref name="height"/>
	/// bytes row by row. A cell whose size is a whole multiple of the table cell repeats each pixel of the shape, so it
	/// loses nothing, and any other size averages the pixels of the shape that its own pixel covers.
	/// </returns>
	internal static byte[] BuildTable(int width, int height)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

		int[,] columnWeights = GetWeights(CellColumns, width);
		int[,] rowWeights = GetWeights(CellRows, height);

		int cellArea = CellColumns * CellRows;
		byte[] table = new byte[s_shapes.Length * width * height];

		for (int shape = 0; shape < s_shapes.Length; shape++)
		{
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					int sum = 0;

					for (int row = 0; row < CellRows; row++)
					{
						for (int column = 0; column < CellColumns; column++)
							sum += columnWeights[x, column] * rowWeights[y, row] * s_cells[(shape * CellSize) + (row * CellColumns) + column];
					}

					table[(((shape * height) + y) * width) + x] = (byte)((sum + (cellArea / 2)) / cellArea);
				}
			}
		}

		return table;
	}

	// The share of each source pixel in each new pixel along one axis, scaled by the new size so that the weights stay whole numbers: a new
	// pixel spans sourceCount / newCount source pixels, so the weights of one new pixel add up to sourceCount.
	private static int[,] GetWeights(int sourceCount, int newCount)
	{
		int[,] weights = new int[newCount, sourceCount];

		for (int index = 0; index < newCount; index++)
		{
			for (int source = 0; source < sourceCount; source++)
			{
				int start = Math.Max(source * newCount, index * sourceCount);
				int end = Math.Min((source + 1) * newCount, (index + 1) * sourceCount);

				weights[index, source] = Math.Max(0, end - start);
			}
		}

		return weights;
	}

	private static byte[] BuildCells()
	{
		byte[] cells = new byte[s_shapes.Length * CellSize];

		for (int character = 0; character < s_shapes.Length; character++)
		{
			for (int cell = 0; cell < CellSize; cell++)
				cells[(character * CellSize) + cell] = (byte)((((s_shapes[character][cell] - '0') * 255) + (FullLevel / 2)) / FullLevel);
		}

		return cells;
	}
}
