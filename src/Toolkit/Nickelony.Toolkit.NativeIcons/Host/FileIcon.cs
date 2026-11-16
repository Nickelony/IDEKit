namespace Nickelony.Toolkit.NativeIcons.Host;

/// <summary>
/// The size of the icon that the shell shows for a file, by the names that the Windows shell gives its image lists.
/// </summary>
public enum FileIconSizeKind
{
	/// <summary>The small icon of a list view, nominally 16 pixels.</summary>
	Small,

	/// <summary>The large icon of an icon view, nominally 32 pixels.</summary>
	Large,

	/// <summary>The extra large icon, nominally 48 pixels.</summary>
	ExtraLarge,

	/// <summary>The jumbo icon, nominally 256 pixels.</summary>
	/// <remarks>
	/// A file whose icon has no image that large gets the extra large image on Windows, so a jumbo result as wide
	/// as the extra large one tells that the file has no larger icon.
	/// </remarks>
	Jumbo,
}

/// <summary>Classifies how a lookup of the icon of a file ended.</summary>
public enum FileIconOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The result holds a raster image in <see cref="FileIconResult.Image"/>.</summary>
	Found = 1,

	/// <summary>
	/// The result holds an SVG file in <see cref="FileIconResult.Svg"/>, because the icon theme holds the icon
	/// as an SVG file.
	/// </summary>
	FoundVector = 2,

	/// <summary>The file or folder does not exist.</summary>
	NotFound = 3,

	/// <summary>The system knows no icon for the path.</summary>
	NoIcon = 4,

	/// <summary>The host operating system offers no lookup of file icons that this package can reach.</summary>
	Unsupported = 5,

	/// <summary>
	/// The system or a tool refused the lookup; <see cref="FileIconResult.Detail"/> names the reason.
	/// </summary>
	Failed = 6,
}

/// <summary>Asks for the icon of one file or folder.</summary>
public sealed record FileIconRequest
{
	private readonly string _filePath = string.Empty;
	private readonly int? _pixelSize;

	/// <summary>The path of the file or folder.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is blank.</exception>
	public required string FilePath
	{
		get => _filePath;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value, nameof(FilePath));
			_filePath = value;
		}
	}

	/// <summary>The size to ask for; the default is <see cref="FileIconSizeKind.Large"/>.</summary>
	public FileIconSizeKind Size { get; init; } = FileIconSizeKind.Large;

	/// <summary>
	/// The edge in pixels to ask for instead of <see cref="Size"/>, or <see langword="null"/> to use it.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is outside the range from 1 to <see cref="RasterImage.MaxSize"/>.
	/// </exception>
	/// <remarks>
	/// Windows takes the smallest of its four sizes that holds the edge, and the jumbo size above 48 pixels,
	/// macOS renders the size asked for, and Linux takes the nearest size of the icon theme.
	/// </remarks>
	public int? PixelSize
	{
		get => _pixelSize;
		init
		{
			if (value is { } size)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(size, 1, nameof(PixelSize));
				ArgumentOutOfRangeException.ThrowIfGreaterThan(size, RasterImage.MaxSize, nameof(PixelSize));
			}

			_pixelSize = value;
		}
	}

	/// <summary>
	/// Whether the lookup may answer with an SVG file of the icon theme; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A host that cannot draw SVG sets <see langword="false"/>, and the lookup then looks for raster images
	/// only and goes on to the next icon name. Windows and macOS always answer with a raster image.
	/// </remarks>
	public bool AllowVector { get; init; } = true;
}

/// <summary>The icon of a file as the lookup found it, or why it found none.</summary>
public sealed record FileIconResult
{
	/// <summary>How the lookup ended.</summary>
	public required FileIconOutcome Outcome { get; init; }

	/// <summary>
	/// The icon as a PNG image whose size is the actual size the system gave, which can differ from the one asked for.
	/// </summary>
	public IconImage? Image { get; init; }

	/// <summary>
	/// The icon as an SVG file, when <see cref="Outcome"/> is <see cref="FileIconOutcome.FoundVector"/>.
	/// </summary>
	public ReadOnlyMemory<byte>? Svg { get; init; }

	/// <summary>The reason of a failure, or a note about the icon.</summary>
	public string? Detail { get; init; }

	/// <summary>
	/// Writes the image as the bytes of an ICO file, which <c>System.Drawing.Icon</c> and most imaging libraries read.
	/// </summary>
	/// <returns>The complete content of an ICO file with the one image.</returns>
	/// <exception cref="InvalidOperationException">
	/// The result holds no raster image, or the image is larger than an ICO file allows.
	/// </exception>
	public byte[] ToIcoBytes()
	{
		if (Image is not { } image)
			throw new InvalidOperationException("The result holds no raster image.");

		return image.Width > IconFileCodec.MaxImageSize || image.Height > IconFileCodec.MaxImageSize
			? throw new InvalidOperationException(
				$"An ICO file holds images of at most {IconFileCodec.MaxImageSize} pixels, and the icon is {image.Width} by {image.Height}."
			)
			: IconFileCodec.Encode(new IconImageSet([image]));
	}
}
