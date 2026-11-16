namespace Nickelony.Toolkit.Windowing;

/// <summary>The native window system that a <see cref="NativeWindow"/> handle belongs to.</summary>
/// <remarks>
/// The enum can grow as the package supports another window system, such as Wayland, so a host that switches
/// over it keeps a default branch.
/// </remarks>
public enum NativeWindowKind
{
	/// <summary>
	/// The handle belongs to no window system this package knows, so asking for attention does nothing.
	/// </summary>
	Unknown = 0,

	/// <summary>A Windows <c>HWND</c>.</summary>
	Win32 = 1,

	/// <summary>A macOS <c>NSWindow</c>.</summary>
	Cocoa = 2,

	/// <summary>An X11 window identifier (<c>XID</c>), as a window of a Linux desktop under X11 has.</summary>
	X11 = 3,
}

/// <summary>The native handle of a top-level window, in the window system it belongs to.</summary>
/// <param name="Handle">
/// The handle as the toolkit reports it: an <c>HWND</c>, an <c>NSWindow</c> pointer or an X11 window identifier.
/// </param>
/// <param name="Kind">The window system of the handle.</param>
public readonly record struct NativeWindow(nint Handle, NativeWindowKind Kind);
