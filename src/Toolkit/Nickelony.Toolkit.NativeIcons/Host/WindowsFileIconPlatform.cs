using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Host;

/// <summary>Looks up the icon of a file in the system image lists of the Windows shell.</summary>
/// <remarks>
/// <para>
/// The lookup finds the index of the icon of the path, opens the system image list of the size,
/// and asks it for the icon without the overlays. When that icon carries no alpha channel, it asks again for the icon
/// with its mask. The jumbo list belongs to Windows Vista and later, and the extra large list stands
/// in where it is missing.
/// </para>
/// <para>
/// The size of the image is the size the list holds, which is the nominal edge of the shell size scaled by the display
/// settings of the machine, and a file with no large icon gets a smaller one.
/// </para>
/// <para>
/// The jumbo list always holds the full edge. For a file whose icon has no image that large,
/// the shell draws the extra large image into the top-left corner of an empty canvas. The lookup cuts that corner
/// out when nothing else is visible, so the jumbo result has the size of the extra large one and the widths of the two
/// tell that the file has no larger icon.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WindowsFileIconPlatform : IFileIconPlatform
{
	// ILD_IMAGE draws the plain image of the list, and ILD_TRANSPARENT draws it through its mask.
	private const int PlainImage = 0x20;
	private const int MaskedImage = 0x1;

	public bool IsAvailable => true;

	public FileIconResult Get(string filePath, FileIconSizeKind sizeKind, int pixelSize, bool allowVector)
	{
		if (!File.Exists(filePath) && !Directory.Exists(filePath))
			return new FileIconResult { Outcome = FileIconOutcome.NotFound, Detail = $"'{filePath}' does not exist." };

		if (ShellIconInterop.GetSystemIconIndex(filePath) is not { } index)
			return new FileIconResult { Outcome = FileIconOutcome.NoIcon, Detail = "The shell knows no icon for the path." };

		FileIconSizeKind listKind = sizeKind;
		IShellImageList? list = ShellIconInterop.GetImageList(ListOf(sizeKind));

		if (list is null && sizeKind == FileIconSizeKind.Jumbo)
		{
			listKind = FileIconSizeKind.ExtraLarge;
			list = ShellIconInterop.GetImageList(ListOf(listKind));
		}

		if (list is null)
			return new FileIconResult { Outcome = FileIconOutcome.Failed, Detail = "The shell opened no image list of that size." };

		RasterImage? found = ReadIcon(list, index);

		if (found is not null && listKind == FileIconSizeKind.Jumbo)
			found = CropToExtraLarge(found, index);

		return found is null
			? new FileIconResult { Outcome = FileIconOutcome.NoIcon, Detail = "The image list gave no icon for the path." }
			: new FileIconResult { Outcome = FileIconOutcome.Found, Image = IconImage.FromPng(found) };
	}

	/// <summary>Reads the icon at an index of a list, and releases the list.</summary>
	private static RasterImage? ReadIcon(IShellImageList list, int index)
	{
		try
		{
			RasterImage? found = null;

			foreach (int flags in new[] { PlainImage, MaskedImage })
			{
				if (list.GetIcon(index, flags, out IntPtr icon) != 0 || icon == IntPtr.Zero)
					continue;

				try
				{
					found = ShellIconInterop.ReadIcon(icon) ?? found;
				}
				finally
				{
					ShellIconInterop.DestroyHandle(icon);
				}

				if (found is not null && HasTransparency(found))
					break;
			}

			return found;
		}
		finally
		{
			_ = Marshal.ReleaseComObject(list);
		}
	}

	/// <summary>Cuts the extra large image out of a jumbo image that holds nothing else.</summary>
	/// <remarks>
	/// The jumbo list always has the full edge, and for a file whose icon has no image that large the shell draws
	/// the extra large image into the top-left corner of an empty canvas.
	/// </remarks>
	private static RasterImage CropToExtraLarge(RasterImage jumbo, int index)
	{
		if (ShellIconInterop.GetImageList(ListOf(FileIconSizeKind.ExtraLarge)) is not { } list)
			return jumbo;

		return ReadIcon(list, index) is { } extraLarge ? PixelOperations.CropToTopLeft(jumbo, extraLarge.Width, extraLarge.Height) : jumbo;
	}

	/// <summary>The index of the system image list that holds the size.</summary>
	private static int ListOf(FileIconSizeKind kind)
	{
		return kind switch
		{
			FileIconSizeKind.Small => 1,
			FileIconSizeKind.Large => 0,
			FileIconSizeKind.ExtraLarge => 2,
			_ => 4,
		};
	}

	/// <summary>
	/// Whether the image has an alpha channel that tells shape, which a plain 32-bit image without one lacks.
	/// </summary>
	private static bool HasTransparency(RasterImage image)
	{
		ReadOnlySpan<byte> pixels = image.Pixels.Span;

		for (int i = 3; i < pixels.Length; i += 4)
		{
			if (pixels[i] != 255)
				return true;
		}

		return false;
	}
}
