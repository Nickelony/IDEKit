using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.Icons.Host;

/// <summary>Looks up the icon of a file from its MIME type and the icon theme of the desktop.</summary>
/// <remarks>
/// <para>
/// The lookup finds the MIME type of the path, lists the icon names for the type, and tries each name in turn:
/// first a raster image in the theme the desktop is set to, its parents and <c>hicolor</c>, then, when the request allows,
/// an SVG file, and finally the loose files of the pixmaps folder. The image has the size of the nearest folder of the theme, which can differ
/// from the size asked for. A PNG that has more pixels than a square of 1024 pixels or of the size asked for, whichever is larger, counts as damaged
/// and is skipped.
/// </para>
/// <para>
/// The platform reads the setting of the icon theme when it first needs it and keeps the name, so a host that follows a change of theme at run time
/// creates a new service.
/// </para>
/// </remarks>
internal sealed class LinuxFileIconPlatform : IFileIconPlatform
{
	private const string DefaultTheme = "hicolor";

	// A theme holds icons up to 512 pixels at twice the scale, so a PNG with more than this edge or the edge asked for is not an icon.
	private const int MaxThemeEdge = 1024;

	private readonly MimeTypeResolver _mime;
	private readonly IconThemeResolver _themes;
	private readonly Lazy<string> _theme;
	private readonly string _pixmapsFolder;

	internal LinuxFileIconPlatform(XdgRoots roots, Func<string, string?> getVariable, IProcessRunner runner)
	{
		_mime = new MimeTypeResolver(roots.MimeFolders, runner);
		_themes = new IconThemeResolver(roots.IconFolders);
		_theme = new Lazy<string>(() => new DesktopSettingsReader(roots, getVariable, runner).ReadIconTheme() ?? DefaultTheme);
		_pixmapsFolder = roots.PixmapsFolder;
	}

	public bool IsAvailable => true;

	/// <summary>Creates the platform for the user that runs the host.</summary>
	internal static LinuxFileIconPlatform ForCurrentUser(IProcessRunner runner) =>
		new(XdgRoots.FromEnvironment(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Environment.GetEnvironmentVariable, runner);

	public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector)
	{
		if (!File.Exists(filePath) && !Directory.Exists(filePath))
			return new FileIconResult { Outcome = FileIconOutcome.NotFound, Detail = $"'{filePath}' does not exist." };

		string mimeType = _mime.Resolve(filePath);

		foreach (string name in _mime.IconNamesOf(mimeType))
		{
			if (ReadRaster(_themes.Find(iconName: name, size: pixelSize, theme: _theme.Value, extension: "png") ?? LoosePixmap(name), pixelSize) is { } image)
				return new FileIconResult { Outcome = FileIconOutcome.Found, Image = image };

			if (allowVector && _themes.Find(iconName: name, size: pixelSize, theme: _theme.Value, extension: "svg") is { } svgPath && ReadBytes(svgPath) is { } svg)
				return new FileIconResult { Outcome = FileIconOutcome.FoundVector, Svg = svg };
		}

		return new FileIconResult { Outcome = FileIconOutcome.NoIcon, Detail = $"The theme '{_theme.Value}' holds no icon for the type {mimeType}." };
	}

	private string? LoosePixmap(string name)
	{
		string path = Path.Combine(_pixmapsFolder, $"{name}.png");
		return File.Exists(path) ? path : null;
	}

	private static IconImage? ReadRaster(string? path, int pixelSize)
	{
		if (path is null || ReadBytes(path) is not { } bytes)
			return null;

		int edge = Math.Max(pixelSize, MaxThemeEdge);

		try
		{
			RasterImage raster = PngCodec.Decode(bytes, maxPixels: edge * edge);
			return new IconImage(width: raster.Width, height: raster.Height, bitsPerPixel: 32, data: bytes);
		}
		catch (InvalidDataException)
		{
			// A damaged file in the theme is skipped, and the lookup goes on to the next icon name.
			return null;
		}
	}

	private static byte[]? ReadBytes(string path)
	{
		try
		{
			return File.ReadAllBytes(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A file that cannot be read gives no icon, and the lookup goes on to the next icon name.
			return null;
		}
	}
}
