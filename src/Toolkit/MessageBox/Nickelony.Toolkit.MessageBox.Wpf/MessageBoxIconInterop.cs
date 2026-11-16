using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Nickelony.Toolkit.MessageBox.Wpf;

/// <summary>
/// Loads the system icon of a message box, hides the title bar icon of its window and checks a window handle,
/// through the Win32 calls WPF does not wrap.
/// </summary>
internal static class MessageBoxIconInterop
{
	private const int ExtendedStyleIndex = -20;
	private const int DialogModalFrameStyle = 0x0001;

	private const uint SetWindowPositionFrameChanged = 0x0020;
	private const uint SetWindowPositionNoMove = 0x0002;
	private const uint SetWindowPositionNoSize = 0x0001;
	private const uint SetWindowPositionNoZOrder = 0x0004;

	private delegate int LoadIconWithScaleDown(IntPtr instance, int name, int width, int height, out IntPtr icon);

	/// <summary>
	/// Loads the system icon of a message box at the given size, scaled down by the common controls where they can.
	/// </summary>
	internal static ImageSource LoadSystemIcon(MessageBoxIcon icon, int width, int height)
	{
		int name = GetSystemIconName(icon);
		IntPtr handle = LoadScaled(name, Math.Max(width, 1), Math.Max(height, 1));

		if (handle == IntPtr.Zero)
			handle = LoadIcon(IntPtr.Zero, new IntPtr(name));

		try
		{
			BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

			source.Freeze();

			return source;
		}
		finally
		{
			_ = DestroyIcon(handle);
		}
	}

	/// <summary>Returns whether the handle names an existing window.</summary>
	internal static bool IsWindow(nint handle) => IsWindowNative(handle);

	/// <summary>Hides the icon in the title bar of the window, which the dialog frame style leaves out.</summary>
	internal static void HideTitleBarIcon(Window window)
	{
		IntPtr handle = new WindowInteropHelper(window).Handle;
		int style = GetWindowLong(handle, ExtendedStyleIndex);

		_ = SetWindowLong(handle, ExtendedStyleIndex, style | DialogModalFrameStyle);

		_ = SetWindowPos(
			window: handle,
			insertAfter: IntPtr.Zero,
			x: 0,
			y: 0,
			width: 0,
			height: 0,
			flags: SetWindowPositionNoMove | SetWindowPositionNoSize | SetWindowPositionNoZOrder | SetWindowPositionFrameChanged
		);
	}

	// The system icon identifiers (IDI_ERROR, IDI_QUESTION, IDI_WARNING and IDI_INFORMATION) of user32.
	private static int GetSystemIconName(MessageBoxIcon icon)
	{
		return icon switch
		{
			MessageBoxIcon.Error => 32513,
			MessageBoxIcon.Question => 32514,
			MessageBoxIcon.Warning => 32515,
			MessageBoxIcon.Information => 32516,
			_ => throw new ArgumentOutOfRangeException(nameof(icon), "The icon has no system icon."),
		};
	}

	// Version 6 of the common controls scales the icon to the size, and an earlier version has no such call.
	private static IntPtr LoadScaled(int name, int width, int height)
	{
		IntPtr library = LoadLibrary("comctl32.dll");

		if (library == IntPtr.Zero)
			return IntPtr.Zero;

		try
		{
			IntPtr address = GetProcAddress(library, "LoadIconWithScaleDown");

			if (address == IntPtr.Zero)
				return IntPtr.Zero;

			LoadIconWithScaleDown load = Marshal.GetDelegateForFunctionPointer<LoadIconWithScaleDown>(address);

			return load(IntPtr.Zero, name, width, height, out IntPtr icon) == 0 ? icon : IntPtr.Zero;
		}
		finally
		{
			_ = FreeLibrary(library);
		}
	}

	[DllImport("user32.dll", EntryPoint = "IsWindow")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowNative(IntPtr window);

	[DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr window, int index);

	[DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr window, int index, int value);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

	[DllImport("user32.dll")]
	private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);

	[DllImport("user32.dll")]
	private static extern int DestroyIcon(IntPtr icon);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryW", ExactSpelling = true)]
	private static extern IntPtr LoadLibrary(string fileName);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
	private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

	[DllImport("kernel32.dll")]
	private static extern bool FreeLibrary(IntPtr module);
}
