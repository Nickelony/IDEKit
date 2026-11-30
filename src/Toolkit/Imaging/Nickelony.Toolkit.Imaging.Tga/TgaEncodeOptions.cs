namespace Nickelony.Toolkit.Imaging.Tga;

/// <summary>The choices of one encode of a TGA file.</summary>
public sealed record TgaEncodeOptions
{
	/// <summary>The options that an encode uses unless the caller gives its own.</summary>
	public static TgaEncodeOptions Default { get; } = new();

	/// <summary>
	/// Whether the encoder run-length codes each row, which shrinks an image with flat areas; defaults to <see langword="false"/>,
	/// which writes the pixels as they are.
	/// </summary>
	public bool UseRunLengthCoding { get; init; }
}
