using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Looks up the icon of a file from its MIME type and the icon theme of the desktop.</summary>
/// <remarks>
/// <para>
/// The lookup tries each icon name of the type in the theme the desktop is set to, its parents and <c>hicolor</c>,
/// and then the loose files of the pixmaps folder. The image has the size of the nearest
/// folder of the theme, which can differ from the size asked for. A PNG with more pixels than a square of 1024 pixels
/// or of the size asked for, whichever is larger, counts as damaged and is skipped.
/// </para>
/// <para>
/// The platform reads the icon theme setting when it first
/// needs it and keeps the name, so a host that follows a theme change at run time creates a new service. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md#the-icon-of-any-file">shell integration guide</see>
/// describes the lookup order.
/// </para>
/// </remarks>
internal sealed class LinuxFileIconPlatform : IFileIconPlatform
{
	private const string DefaultTheme = "hicolor";

	// A theme holds icons up to 512 pixels at twice the scale, so a PNG with more than this edge or the edge asked for is not an icon.
	private const int MaxThemeEdge = 1024;

	private static readonly string[] s_rasterOnly = ["png"];
	private static readonly string[] s_rasterThenVector = ["png", "svg"];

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
	internal static LinuxFileIconPlatform ForCurrentUser(IProcessRunner runner)
	{
		return new(
			XdgRoots.FromEnvironment(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
			Environment.GetEnvironmentVariable,
			runner
		);
	}

	public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector)
	{
		if (!File.Exists(filePath) && !Directory.Exists(filePath))
			return new FileIconResult { Outcome = FileIconOutcome.NotFound, Message = $"'{filePath}' does not exist." };

		string mimeType = _mime.Resolve(filePath);

		IReadOnlyList<string> extensions = allowVector ? s_rasterThenVector : s_rasterOnly;

		foreach (string name in _mime.IconNamesOf(mimeType))
		{
			string? file = _themes.Find(iconName: name, size: pixelSize, theme: _theme.Value, extensions) ?? LoosePixmap(name);

			if (file is null)
				continue;

			if (file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
			{
				if (ReadBytes(file) is { } svg)
					return new FileIconResult { Outcome = FileIconOutcome.FoundVector, Svg = svg };
			}
			else if (ReadRaster(file, pixelSize) is { } image)
			{
				return new FileIconResult { Outcome = FileIconOutcome.Found, Image = image };
			}
		}

		return new FileIconResult { Outcome = FileIconOutcome.NoIcon, Message = $"The theme '{_theme.Value}' holds no icon for the type {mimeType}." };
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
			ImageDecodeResult decoded = PngCodec.Decode(bytes, new ImageDecodeOptions { MaxPixels = edge * edge });

			// A file that is no PNG, too large for an icon, or cut short is skipped like a damaged one.
			return decoded.Succeeded ? new IconImage(width: decoded.Image.Width, height: decoded.Image.Height, bitsPerPixel: 32, data: bytes) : null;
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
