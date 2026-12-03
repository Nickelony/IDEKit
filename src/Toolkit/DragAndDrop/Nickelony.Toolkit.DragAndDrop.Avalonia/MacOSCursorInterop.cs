using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>
/// Reads the position of the pointer on macOS through Quartz, which reports it for the whole screen while a drag
/// of the system runs.
/// </summary>
/// <remarks>
/// The position is in points from the top left corner of the main display, the unit and the origin in which Avalonia
/// places a window on macOS.
/// </remarks>
internal static class MacOSCursorInterop
{
	private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
	private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

	private static readonly Lazy<bool> s_isAvailable = new(CanReachQuartz);

	/// <summary>Returns the position of the pointer.</summary>
	/// <param name="x">The horizontal position when the call returns <see langword="true"/>.</param>
	/// <param name="y">The vertical position when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="false"/> when Quartz cannot be loaded or gives no event, so the caller falls
	/// back to what the window saw.
	/// </returns>
	internal static bool TryGetPosition(out double x, out double y)
	{
		x = 0.0;
		y = 0.0;

		if (!s_isAvailable.Value)
			return false;

		// An event that Quartz creates with no source carries the current location of the pointer.
		IntPtr pointerEvent = CGEventCreate(IntPtr.Zero);

		if (pointerEvent == IntPtr.Zero)
			return false;

		CGPoint location = CGEventGetLocation(pointerEvent);
		CFRelease(pointerEvent);

		x = location.X;
		y = location.Y;

		return true;
	}

	// The first call decides, so a system without Quartz throws once and not on every tick of the timer that follows the pointer.
	private static bool CanReachQuartz()
	{
		try
		{
			IntPtr pointerEvent = CGEventCreate(IntPtr.Zero);

			if (pointerEvent != IntPtr.Zero)
				CFRelease(pointerEvent);

			return true;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return false;
		}
	}

	[DllImport(CoreGraphics)]
	private static extern IntPtr CGEventCreate(IntPtr source);

	[DllImport(CoreGraphics)]
	private static extern CGPoint CGEventGetLocation(IntPtr pointerEvent);

	[DllImport(CoreFoundation)]
	private static extern void CFRelease(IntPtr handle);

	[StructLayout(LayoutKind.Sequential)]
	private struct CGPoint
	{
		internal double X;
		internal double Y;
	}
}
