namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Configures <see cref="IconThemeWriter"/>: the theme and context folders, the sizes, an optional SVG
/// and the upscaling rule.
/// </summary>
public sealed record IconThemeOptions
{
	private static readonly int[] s_defaultSizes = [16, 22, 24, 32, 48, 64, 128, 256, 512];

	private readonly string _themeName = "hicolor";
	private readonly string _context = "apps";

	private readonly IReadOnlyList<int> _sizes = s_defaultSizes;
	private readonly ReadOnlyMemory<byte>? _svg;

	/// <summary>The options with the defaults of every member.</summary>
	public static IconThemeOptions Default { get; } = new();

	/// <summary>
	/// The folder of the theme below <c>share/icons</c>; the default is <c>hicolor</c>, which every desktop falls
	/// back to.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is not a plain folder name.</exception>
	public string ThemeName
	{
		get => _themeName;
		init => _themeName = ValidateFolder(value ?? throw new ArgumentNullException(nameof(ThemeName)), nameof(ThemeName));
	}

	/// <summary>
	/// The context folder inside each size folder, which sorts icons by what they show; the default is <c>apps</c>,
	/// and <c>mimetypes</c> holds the icons of file types.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is not a plain folder name.</exception>
	public string Context
	{
		get => _context;
		init => _context = ValidateFolder(value ?? throw new ArgumentNullException(nameof(Context)), nameof(Context));
	}

	/// <summary>
	/// The edges in pixels of the PNG files to write; the default is 16, 22, 24, 32, 48, 64, 128, 256 and 512.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// A size is outside the range from 1 to <see cref="RasterImage.MaxSize"/>.
	/// </exception>
	public IReadOnlyList<int> Sizes
	{
		get => _sizes;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Sizes));

			if (value.Count == 0)
				throw new ArgumentException("At least one size is needed.", nameof(Sizes));

			foreach (int size in value)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(size, 1, nameof(Sizes));
				ArgumentOutOfRangeException.ThrowIfGreaterThan(size, RasterImage.MaxSize, nameof(Sizes));
			}

			_sizes = [.. value];
		}
	}

	/// <summary>
	/// The bytes of an SVG file to write to the <c>scalable</c> folder, or <see langword="null"/> to write none.
	/// </summary>
	/// <exception cref="ArgumentException">The value holds no <c>&lt;svg</c> element.</exception>
	/// <remarks>
	/// The writer does not draw the SVG file, so the PNG files still come from the source images.
	/// </remarks>
	public ReadOnlyMemory<byte>? Svg
	{
		get => _svg;
		init
		{
			if (value is { } bytes && bytes.Span.IndexOf("<svg"u8) < 0)
				throw new ArgumentException("The bytes hold no svg element.", nameof(Svg));

			_svg = value;
		}
	}

	/// <summary>
	/// Whether a size above the largest square image of the source may be made by enlarging that image;
	/// the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="ApplicationIconWriter"/> enlarges when this flag or <see cref="ApplicationIconRequest.AllowUpscaling"/>
	/// is set.
	/// </remarks>
	public bool AllowUpscaling { get; init; }

	private static string ValidateFolder(string value, string parameterName)
	{
		if (value.Length is 0 or > 64 || value.StartsWith('.') || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '+'))
		{
			throw new ArgumentException(
				"A folder name is from 1 to 64 letters, digits, '-', '_', '.' or '+', and does not start with a dot.",
				parameterName
			);
		}

		return value;
	}
}
