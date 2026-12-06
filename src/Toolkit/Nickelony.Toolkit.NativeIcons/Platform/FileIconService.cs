using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Looks up the icon that the operating system shows for a file or folder, as image bytes a host turns
/// into its own image type.
/// </summary>
/// <remarks>
/// <para>
/// Windows asks the shell for the system image list of the size. macOS asks <c>NSWorkspace</c> and renders
/// the icon to the size asked for. Linux finds the MIME type of the path and the icon of that type in the icon theme
/// that the desktop settings name.
/// </para>
/// <para>
/// The service blocks while it asks, and reports a refusal in the result and never as an exception. It answers
/// <see cref="FileIconOutcome.Unsupported"/> on an operating system it has no lookup for, and
/// <see cref="IsAvailable"/> tells a host before it asks.
/// </para>
/// <para>
/// On Windows and macOS a lookup takes milliseconds. On Linux it starts <c>xdg-mime</c> and <c>gsettings</c>, which can
/// take a few hundred milliseconds and, for a tool that hangs, up to its 10-second timeout plus the grace periods of
/// the process runner. A host calls <see cref="Get(FileIconRequest)"/> off the UI thread.
/// </para>
/// </remarks>
public sealed class FileIconService
{
	private readonly IFileIconPlatform _platform;

	/// <summary>Creates a service for the operating system the host runs on.</summary>
	public FileIconService()
		: this(CreatePlatform()) { }

	internal FileIconService(IFileIconPlatform platform) => _platform = platform;

	/// <summary>
	/// Whether the operating system offers a lookup that this package can reach;
	/// <see langword="false"/> makes every lookup answer unsupported.
	/// </summary>
	public bool IsAvailable => _platform.IsAvailable;

	/// <summary>Looks up the icon of a file or folder at one of the four shell sizes.</summary>
	/// <param name="filePath">The path of the file or folder, which must exist.</param>
	/// <param name="size">The size to ask for.</param>
	/// <returns>The icon, or the reason there is none.</returns>
	/// <exception cref="ArgumentException"><paramref name="filePath"/> is blank.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="size"/> is not a member of <see cref="FileIconSizeKind"/>.
	/// </exception>
	/// <remarks>
	/// This overload answers raster images only. A host that can draw SVG passes a <see cref="FileIconRequest"/>
	/// that sets <see cref="FileIconRequest.AllowVector"/> to <see langword="true"/> to <see cref="Get(FileIconRequest)"/>.
	/// </remarks>
	public FileIconResult Get(string filePath, FileIconSizeKind size)
	{
		ArgumentNullException.ThrowIfNull(filePath);
		return Get(new FileIconRequest { FilePath = filePath, Size = size });
	}

	/// <summary>Looks up the icon of a file or folder.</summary>
	/// <param name="request">The path and the size to ask for.</param>
	/// <returns>The icon, or the reason there is none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The size of <paramref name="request"/> is not a member of <see cref="FileIconSizeKind"/>.
	/// </exception>
	public FileIconResult Get(FileIconRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!Enum.IsDefined(request.Size))
			throw new ArgumentOutOfRangeException(nameof(request), request.Size, "The size is not a member of FileIconSizeKind.");

		int pixelSize = request.PixelSize ?? NominalSize(request.Size);
		FileIconSizeKind kind = request.PixelSize is null ? request.Size : NearestKind(pixelSize);

		return _platform.Get(filePath: request.FilePath, sizeKind: kind, pixelSize, allowVector: request.AllowVector);
	}

	/// <summary>The edge in pixels that the shell size names.</summary>
	internal static int NominalSize(FileIconSizeKind kind)
	{
		return kind switch
		{
			FileIconSizeKind.Small => 16,
			FileIconSizeKind.Large => 32,
			FileIconSizeKind.ExtraLarge => 48,
			_ => 256,
		};
	}

	/// <summary>
	/// The shell size whose nominal edge is the smallest one that reaches the edge asked for, or the largest.
	/// </summary>
	internal static FileIconSizeKind NearestKind(int pixelSize)
	{
		return pixelSize switch
		{
			<= 16 => FileIconSizeKind.Small,
			<= 32 => FileIconSizeKind.Large,
			<= 48 => FileIconSizeKind.ExtraLarge,
			_ => FileIconSizeKind.Jumbo,
		};
	}

	private static IFileIconPlatform CreatePlatform()
	{
		if (OperatingSystem.IsWindows())
			return new WindowsFileIconPlatform();

		if (OperatingSystem.IsMacOS())
			return new MacOSFileIconPlatform(new MacOSFileIconRenderer());

		if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
			return LinuxFileIconPlatform.ForCurrentUser(new ProcessRunner());

		return new UnsupportedFileIconPlatform();
	}
}
