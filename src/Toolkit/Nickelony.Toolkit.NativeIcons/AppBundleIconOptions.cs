namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Configures <see cref="AppBundleIconWriter"/>: the name of the icon file, the sizes it holds and whether a missing
/// size may be enlarged.
/// </summary>
public sealed record AppBundleIconOptions
{
	private readonly string _iconFileName = "AppIcon";
	private readonly IReadOnlyList<int> _sizes = IcnsCodec.SupportedSizes;

	/// <summary>The options with the defaults of every member.</summary>
	public static AppBundleIconOptions Default { get; } = new();

	/// <summary>
	/// The name of the icon file below <c>Contents/Resources</c>, without its <c>.icns</c> extension,
	/// which is also the value of <c>CFBundleIconFile</c>; the default is <c>AppIcon</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The value is blank, ends in <c>.icns</c>, or holds a path separator or a control character.
	/// </exception>
	public string IconFileName
	{
		get => _iconFileName;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(IconFileName));

			if (
				string.IsNullOrWhiteSpace(value)
				|| value.EndsWith(".icns", StringComparison.OrdinalIgnoreCase)
				|| value.Any(c => char.IsControl(c) || c is '/' or '\\' or ':')
			)
			{
				throw new ArgumentException(
					"The icon file name is a plain name without a folder and without the .icns extension.",
					nameof(IconFileName)
				);
			}

			_iconFileName = value;
		}
	}

	/// <summary>
	/// The pixel sizes of the images in the file; the default is every size in <see cref="IcnsCodec.SupportedSizes"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The value is empty or holds a size that is not in <see cref="IcnsCodec.SupportedSizes"/>.
	/// </exception>
	public IReadOnlyList<int> Sizes
	{
		get => _sizes;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Sizes));

			if (value.Count == 0 || value.Any(size => !IcnsCodec.SupportedSizes.Contains(size)))
				throw new ArgumentException("The sizes are some of the sizes that an .icns file holds.", nameof(Sizes));

			_sizes = [.. value];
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
}
