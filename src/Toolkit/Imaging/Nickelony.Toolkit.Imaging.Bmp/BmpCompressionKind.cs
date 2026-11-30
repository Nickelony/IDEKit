namespace Nickelony.Toolkit.Imaging.Bmp;

/// <summary>How the pixel rows of a bitmap are stored.</summary>
internal enum BmpCompressionKind
{
	/// <summary>The rows are stored as they are.</summary>
	Rgb = 0,

	/// <summary>Run-length coded rows of 8-bit palette indices.</summary>
	Rle8 = 1,

	/// <summary>Run-length coded rows of 4-bit palette indices.</summary>
	Rle4 = 2,

	/// <summary>Uncompressed rows of 16-bit or 32-bit pixels whose channels the bit field masks select.</summary>
	BitFields = 3,

	/// <summary>The same as <see cref="BitFields"/>, with four masks that include the alpha channel.</summary>
	AlphaBitFields = 6,

	/// <summary>A compression that the specifications define and this decoder does not read, such as JPEG or PNG.</summary>
	Unsupported = -1,
}
