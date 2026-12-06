namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Names the icon files, bundles and folders to write from one source image set, one property for each target.
/// </summary>
/// <remarks>
/// <para>
/// A target is written when its path is set, so a request names the platforms
/// a build produces for: a Windows executable or an <c>.ico</c> file, a macOS bundle or an <c>.icns</c> file,
/// and a Linux installation prefix. At least one path is required.
/// </para>
/// <para>
/// Each target scales the source to its own sizes: <see cref="WindowsSizes"/> for the executable
/// and the <c>.ico</c> file, the sizes of <see cref="BundleOptions"/> for the bundle and the <c>.icns</c> file,
/// and the sizes of <see cref="ThemeOptions"/> for the Linux tree.
/// </para>
/// </remarks>
public sealed record ApplicationIconRequest
{
	private static readonly int[] s_defaultWindowsSizes = [16, 20, 24, 32, 40, 48, 64, 256];

	private IReadOnlyList<int> _windowsSizes = s_defaultWindowsSizes;

	/// <summary>The images to make every icon from; one large square image is enough.</summary>
	public required IconImageSet Source { get; init; }

	/// <summary>
	/// Whether every target may make a size above the largest square image of the source by enlarging that image;
	/// the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A target also enlarges when its own <see cref="BundleOptions"/> or <see cref="ThemeOptions"/> allow it, so this
	/// flag turns upscaling on for all targets and the options turn it on for the targets they configure. The Windows
	/// targets take this flag alone, because they have no options of their own.
	/// </remarks>
	public bool AllowUpscaling { get; init; }

	/// <summary>The path of a Windows executable or library whose icon group is replaced.</summary>
	public string? ExecutablePath { get; init; }

	/// <summary>
	/// The resource ids of the icon group of <see cref="ExecutablePath"/>;
	/// <see langword="null"/> takes <see cref="ExecutableIconOptions.Default"/>.
	/// </summary>
	public ExecutableIconOptions? ExecutableOptions { get; init; }

	/// <summary>The path of an <c>.ico</c> file to write.</summary>
	public string? IcoFilePath { get; init; }

	/// <summary>
	/// The edges in pixels of the images in the executable and the <c>.ico</c> file;
	/// defaults to 16, 20, 24, 32, 40, 48, 64 and 256.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// A size is outside the range from 1 to <see cref="IcoCodec.MaxImageSize"/>.
	/// </exception>
	/// <remarks>
	/// The defaults cover the display scales of Windows. The sizes below 256 are stored as bitmaps and 256 as PNG.
	/// </remarks>
	public IReadOnlyList<int> WindowsSizes
	{
		get => _windowsSizes;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(WindowsSizes));

			if (value.Count == 0)
				throw new ArgumentException("At least one size is needed.", nameof(WindowsSizes));

			foreach (int size in value)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(size, 1, nameof(WindowsSizes));
				ArgumentOutOfRangeException.ThrowIfGreaterThan(size, IcoCodec.MaxImageSize, nameof(WindowsSizes));
			}

			_windowsSizes = [.. value];
		}
	}

	/// <summary>
	/// The path of a macOS application bundle (<c>.app</c>) whose icon file and property list are written.
	/// </summary>
	public string? BundlePath { get; init; }

	/// <summary>
	/// The file name and the sizes of the icon file of <see cref="BundlePath"/> and of <see cref="IcnsFilePath"/>;
	/// <see langword="null"/> takes <see cref="AppBundleIconOptions.Default"/>.
	/// </summary>
	public AppBundleIconOptions? BundleOptions { get; init; }

	/// <summary>The path of an <c>.icns</c> file to write.</summary>
	public string? IcnsFilePath { get; init; }

	/// <summary>
	/// The prefix of a Linux installation, such as a staging folder, below which <c>share/icons</c> is written.
	/// </summary>
	public string? ThemePrefixFolderPath { get; init; }

	/// <summary>The name of the Linux icon, which is required with <see cref="ThemePrefixFolderPath"/>.</summary>
	public string? ThemeIconName { get; init; }

	/// <summary>
	/// The theme, context, sizes and SVG of the Linux tree;
	/// <see langword="null"/> takes <see cref="IconThemeOptions.Default"/>.
	/// </summary>
	public IconThemeOptions? ThemeOptions { get; init; }
}

/// <summary>What <see cref="ApplicationIconWriter"/> did for each target of a request.</summary>
public sealed record ApplicationIconResult
{
	/// <summary>
	/// One result for each target the request named,
	/// in the order executable, <c>.ico</c> file, bundle, <c>.icns</c> file, Linux tree.
	/// </summary>
	public required IReadOnlyList<IconTargetResult> Targets { get; init; }

	/// <summary>Whether every target was written, with every requested size or with some of them.</summary>
	public bool Succeeded => Targets.Count > 0 && Targets.All(target => target.Succeeded);
}
