using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>Looks up the icon of a file in the system image lists of the Windows shell.</summary>
/// <remarks>
/// <para>
/// The lookup asks the shell for the index of the icon and opens the system image list of the size, without overlays.
/// An icon with no alpha channel takes its transparency from its mask. The jumbo list belongs to Windows
/// Vista and later, and the extra large list stands in where it is missing.
/// </para>
/// <para>
/// The image has the size the list holds, which is the nominal edge of the shell
/// size scaled by the display settings, and a file with no large icon gets a smaller one. A jumbo image that the shell
/// drew from the extra large one is cut to that size, so equal widths show that the file has no larger icon. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ShellIntegrationGuide.md#the-icon-of-any-file">shell integration guide</see>
/// describes the cut.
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
			return new FileIconResult { Outcome = FileIconOutcome.NotFound, Message = $"'{filePath}' does not exist." };

		if (ShellIconInterop.GetSystemIconIndex(filePath) is not { } index)
			return new FileIconResult { Outcome = FileIconOutcome.NoIcon, Message = "The shell knows no icon for the path." };

		FileIconSizeKind listKind = sizeKind;
		IShellImageList? list = ShellIconInterop.GetImageList(ListOf(sizeKind));

		if (list is null && sizeKind == FileIconSizeKind.Jumbo)
		{
			listKind = FileIconSizeKind.ExtraLarge;
			list = ShellIconInterop.GetImageList(ListOf(listKind));
		}

		if (list is null)
			return new FileIconResult { Outcome = FileIconOutcome.Failed, Message = "The shell opened no image list of that size." };

		RasterImage? found = ReadIcon(list, index);

		if (found is not null && listKind == FileIconSizeKind.Jumbo)
			found = CropToExtraLarge(found, index);

		return found is null
			? new FileIconResult { Outcome = FileIconOutcome.NoIcon, Message = "The image list gave no icon for the path." }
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

		return ReadIcon(list, index) is { } extraLarge ? ShellPixelOperations.CropToTopLeft(jumbo, extraLarge.Width, extraLarge.Height) : jumbo;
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
