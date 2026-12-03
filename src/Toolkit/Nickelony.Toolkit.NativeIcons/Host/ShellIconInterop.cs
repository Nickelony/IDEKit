using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>
/// Calls the Windows shell for the icon of a file and turns the icon handle into pixels without <c>System.Drawing</c>.
/// </summary>
/// <remarks>
/// The shell keeps the icons of files in system image lists, one for each size.
/// <see cref="GetSystemIconIndex"/> finds the index of a file's icon in them, <see cref="GetImageList"/> opens the list
/// of a size, and <see cref="ReadIcon"/> reads the color and mask bitmaps of a handle that the list gave out.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class ShellIconInterop
{
	private const uint FileAttributeNormal = 0x80;
	private const uint GetSystemIconIndexFlag = 0x4000;
	private const uint DibRgbColors = 0;
	private const uint ChangeNotifyAssociationChanged = 0x08000000;

	private static readonly Guid s_imageListId = new("46EB5926-582E-4017-9FDF-E8998DAA0950");

	/// <summary>
	/// Finds the index in the system image lists of the icon that the shell shows for an existing path.
	/// </summary>
	/// <returns>The index, or <see langword="null"/> when the shell knows no icon.</returns>
	internal static int? GetSystemIconIndex(string path)
	{
		var info = new ShellFileInfo();

		IntPtr list = SHGetFileInfoW(
			pszPath: path,
			dwFileAttributes: FileAttributeNormal,
			psfi: ref info,
			cbFileInfo: (uint)Marshal.SizeOf<ShellFileInfo>(),
			uFlags: GetSystemIconIndexFlag
		);

		return list == IntPtr.Zero ? null : info._iconIndex;
	}

	/// <summary>Opens the system image list of a size; 0 is large, 1 small, 2 extra large and 4 jumbo.</summary>
	/// <returns>
	/// The list, which the caller releases with <see cref="Marshal.ReleaseComObject"/>,
	/// or <see langword="null"/> when the size is unavailable.
	/// </returns>
	internal static IShellImageList? GetImageList(int size)
	{
		Guid id = s_imageListId;
		return SHGetImageList(size, ref id, out IShellImageList? list) == 0 ? list : null;
	}

	/// <summary>Reads the pixels of an icon handle.</summary>
	/// <returns>
	/// The pixels, or <see langword="null"/> when the icon has no color bitmap or the bitmaps cannot be read.
	/// </returns>
	internal static RasterImage? ReadIcon(IntPtr icon)
	{
		if (!GetIconInfo(icon, out IconInfo info))
			return null;

		try
		{
			if (info._colorBitmap == IntPtr.Zero)
				return null;

			IntPtr context = GetDC(IntPtr.Zero);

			if (context == IntPtr.Zero)
				return null;

			try
			{
				var header = new BitmapInfoHeader { _size = 40 };

				if (
					GetDIBits(hdc: context, hbm: info._colorBitmap, start: 0, cLines: 0, lpvBits: IntPtr.Zero, lpbmi: ref header, usage: DibRgbColors)
					== 0
				)
				{
					return null;
				}

				int width = header._width;
				int height = Math.Abs(header._height);

				if (width < 1 || height < 1 || width > RasterImage.MaxSize || height > RasterImage.MaxSize)
					return null;

				byte[]? color = ReadBits(context, bitmap: info._colorBitmap, width, height);

				if (color is null)
					return null;

				// An icon without an alpha channel holds its transparency in the mask bitmap, where a white pixel leaves the icon out.
				bool hasAlpha = false;

				for (int i = 3; i < color.Length && !hasAlpha; i += 4)
					hasAlpha = color[i] != 0;

				byte[]? mask = hasAlpha || info._maskBitmap == IntPtr.Zero ? null : ReadBits(context, bitmap: info._maskBitmap, width, height);
				byte[] rgba = new byte[color.Length];

				for (int i = 0; i < color.Length; i += 4)
				{
					rgba[i] = color[i + 2];
					rgba[i + 1] = color[i + 1];
					rgba[i + 2] = color[i];

					rgba[i + 3] =
						hasAlpha ? color[i + 3]
						: mask is not null && mask[i] != 0 ? (byte)0
						: (byte)255;
				}

				return new RasterImage(width, height, rgba);
			}
			finally
			{
				_ = ReleaseDC(IntPtr.Zero, context);
			}
		}
		finally
		{
			if (info._colorBitmap != IntPtr.Zero)
				_ = DeleteObject(info._colorBitmap);

			if (info._maskBitmap != IntPtr.Zero)
				_ = DeleteObject(info._maskBitmap);
		}
	}

	/// <summary>Frees an icon handle that the image list gave out.</summary>
	internal static void DestroyHandle(IntPtr icon) => _ = DestroyIcon(icon);

	/// <summary>
	/// Tells the shell that file associations changed, which makes it drop the icons it cached for files.
	/// </summary>
	internal static void NotifyAssociationChanged() =>
		SHChangeNotify(wEventId: ChangeNotifyAssociationChanged, uFlags: 0, dwItem1: IntPtr.Zero, dwItem2: IntPtr.Zero);

	private static byte[]? ReadBits(IntPtr context, IntPtr bitmap, int width, int height)
	{
		var header = new BitmapInfoHeader
		{
			_size = 40,
			_width = width,
			_height = -height,
			_planes = 1,
			_bitCount = 32,
		};

		byte[] bits = new byte[width * height * 4];

		return GetDIBits(hdc: context, hbm: bitmap, start: 0, cLines: (uint)height, lpvBits: bits, lpbmi: ref header, usage: DibRgbColors) == height
			? bits
			: null;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, ref ShellFileInfo psfi, uint cbFileInfo, uint uFlags);

	[DllImport("shell32.dll")]
	private static extern int SHGetImageList(int iImageList, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellImageList? ppv);

	[DllImport("shell32.dll")]
	private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetIconInfo(IntPtr hIcon, out IconInfo piconinfo);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DestroyIcon(IntPtr hIcon);

	[DllImport("user32.dll")]
	private static extern IntPtr GetDC(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

	[DllImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DeleteObject(IntPtr hObject);

	[DllImport("gdi32.dll", EntryPoint = "GetDIBits")]
	private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, IntPtr lpvBits, ref BitmapInfoHeader lpbmi, uint usage);

	[DllImport("gdi32.dll", EntryPoint = "GetDIBits")]
	private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, byte[] lpvBits, ref BitmapInfoHeader lpbmi, uint usage);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ShellFileInfo
	{
		internal IntPtr _iconHandle;
		internal int _iconIndex;
		internal uint _attributes;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		internal string _displayName;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
		internal string _typeName;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct IconInfo
	{
		[MarshalAs(UnmanagedType.Bool)]
		internal bool _isIcon;

		internal uint _hotspotX;
		internal uint _hotspotY;

		internal IntPtr _maskBitmap;
		internal IntPtr _colorBitmap;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BitmapInfoHeader
	{
		internal uint _size;

		internal int _width;
		internal int _height;

		internal ushort _planes;
		internal ushort _bitCount;

		internal uint _compression;
		internal uint _imageSize;

		internal int _pixelsPerMeterX;
		internal int _pixelsPerMeterY;

		internal uint _colorsUsed;
		internal uint _colorsImportant;
	}
}
