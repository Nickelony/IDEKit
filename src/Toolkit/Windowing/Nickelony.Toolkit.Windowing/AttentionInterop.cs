using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Windowing;

/// <summary>Marks a window as one that wants attention through the native calls of Windows, macOS and X11.</summary>
/// <remarks>
/// A call that the platform lacks, because its library or entry point is missing, answers <see langword="null"/>,
/// so a host on a platform without the call goes on. Each call answers the action that takes
/// the request back, which runs at most once.
/// </remarks>
internal static class AttentionInterop
{
	// FlashWindowEx: FLASHW_ALL (caption and taskbar button) with FLASHW_TIMERNOFG (until the window is in front), and FLASHW_STOP.
	private const uint FlashUntilInFront = 0x3 | 0xC;
	private const uint FlashStop = 0;

	// NSCriticalRequest bounces the Dock icon until the application is active, and NSInformationalRequest bounces it once.
	private const nint CriticalRequest = 0;

	// XWMHints.flags: XUrgencyHint.
	private const long UrgencyHint = 1L << 8;

	private const string User32 = "user32.dll";
	private const string ObjcLibrary = "/usr/lib/libobjc.A.dylib";
	private const string AppKitLibrary = "/System/Library/Frameworks/AppKit.framework/AppKit";
	private const string X11Library = "libX11.so.6";

	internal static Action? FlashWin32(nint window)
	{
		if (!OperatingSystem.IsWindows() || window == 0)
			return null;

		try
		{
			FlashInfo start = NewFlashInfo(window, FlashUntilInFront);

			// FlashWindowEx answers whether the window was active before the call, so the answer says nothing about the call itself.
			_ = FlashWindowEx(ref start);

			return () =>
			{
				FlashInfo stop = NewFlashInfo(window, FlashStop);
				_ = FlashWindowEx(ref stop);
			};
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	internal static Action? BounceCocoa(nint window)
	{
		if (!OperatingSystem.IsMacOS())
			return null;

		try
		{
			_ = NativeLibrary.TryLoad(AppKitLibrary, out _);

			nint application = SendMessage(GetClassByName(NullTerminated("NSApplication")), RegisterSelector(NullTerminated("sharedApplication")));

			if (application == 0)
				return null;

			nint request = SendMessageWithInteger(application, RegisterSelector(NullTerminated("requestUserAttention:")), CriticalRequest);

			return () => SendMessageWithInteger(application, RegisterSelector(NullTerminated("cancelUserAttentionRequest:")), request);
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	internal static Action? MarkUrgentX11(nint window)
	{
		if (!OperatingSystem.IsLinux() || window == 0)
			return null;

		try
		{
			return SetUrgency(window, urgent: true) ? () => SetUrgency(window, urgent: false) : null;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	// The hint is set through a display connection of its own, because the identifier of a window belongs to the server and not to a connection
	// of the toolkit. XWMHints begins with its flags, a C long, and the rest stays as the window has it.
	private static bool SetUrgency(nint window, bool urgent)
	{
		nint display = XOpenDisplay(0);

		if (display == 0)
			return false;

		try
		{
			nint hints = XGetWMHints(display, window);

			if (hints == 0)
				hints = XAllocWMHints();

			if (hints == 0)
				return false;

			try
			{
				long flags = Marshal.ReadIntPtr(hints);
				Marshal.WriteIntPtr(hints, (nint)(urgent ? flags | UrgencyHint : flags & ~UrgencyHint));
				_ = XSetWMHints(display, window, hints);
				_ = XFlush(display);

				return true;
			}
			finally
			{
				_ = XFree(hints);
			}
		}
		finally
		{
			_ = XCloseDisplay(display);
		}
	}

	private static byte[] NullTerminated(string text) => [.. System.Text.Encoding.UTF8.GetBytes(text), 0];

	private static FlashInfo NewFlashInfo(nint window, uint flags)
	{
		return new FlashInfo
		{
			_size = (uint)Marshal.SizeOf<FlashInfo>(),
			_window = window,
			_flags = flags,
		};
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct FlashInfo
	{
		internal uint _size;
		internal nint _window;

		internal uint _flags;
		internal uint _count;
		internal uint _timeout;
	}

	[DllImport(User32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool FlashWindowEx(ref FlashInfo info);

	[DllImport(ObjcLibrary, EntryPoint = "objc_getClass")]
	private static extern nint GetClassByName(byte[] name);

	[DllImport(ObjcLibrary, EntryPoint = "sel_registerName")]
	private static extern nint RegisterSelector(byte[] name);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern nint SendMessage(nint receiver, nint selector);

	[DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
	private static extern nint SendMessageWithInteger(nint receiver, nint selector, nint argument);

	[DllImport(X11Library)]
	private static extern nint XOpenDisplay(nint name);

	[DllImport(X11Library)]
	private static extern int XCloseDisplay(nint display);

	[DllImport(X11Library)]
	private static extern nint XGetWMHints(nint display, nint window);

	[DllImport(X11Library)]
	private static extern nint XAllocWMHints();

	[DllImport(X11Library)]
	private static extern int XSetWMHints(nint display, nint window, nint hints);

	[DllImport(X11Library)]
	private static extern int XFlush(nint display);

	[DllImport(X11Library)]
	private static extern int XFree(nint data);
}
