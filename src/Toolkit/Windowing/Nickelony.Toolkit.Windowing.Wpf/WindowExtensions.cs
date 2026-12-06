using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nickelony.Toolkit.Windowing.Wpf;

/// <summary>
/// Fits a WPF <see cref="Window"/> to the monitors that exist now, asks for the attention of the user and shows
/// progress on its taskbar button.
/// </summary>
/// <remarks>
/// <para>
/// The extensions work in the physical pixels of the virtual desktop, which is what <see cref="WindowBounds"/> holds,
/// so a host stores the bounds it reads with <see cref="GetBounds"/> and hands them back to <see cref="FitToScreens"/>
/// at the next start. The pixels match the monitors only in a process that is per-monitor DPI aware,
/// which a host declares in its application manifest; another process reads and writes the scaled coordinates
/// of Windows consistently, so the fit still keeps the window on a monitor.
/// </para>
/// <para>
/// A window that is fitted before it is shown keeps the position, so the host sets
/// <see cref="Window.WindowStartupLocation"/> to <see cref="WindowStartupLocation.Manual"/>.
/// </para>
/// </remarks>
public static class WindowExtensions
{
	/// <summary>
	/// Returns the native handle of a window, creating it without showing the window when it does not exist yet.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The <c>HWND</c> of the window.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public static NativeWindow EnsureNativeWindow(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);
		return new NativeWindow(new WindowInteropHelper(window).EnsureHandle(), NativeWindowKind.Win32);
	}

	/// <summary>
	/// Flashes the taskbar button of the window until the window comes to the front, or until the request is disposed.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The request, which the caller disposes when the window has the attention of the user.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Call it on the UI thread of the window.
	/// </remarks>
	public static WindowAttentionHandle RequestAttention(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);
		return WindowAttentionHandle.Request(window.EnsureNativeWindow());
	}

	/// <summary>Creates the progress that the taskbar button of the window shows.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The handle, which the caller disposes when the window stops showing the progress.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Call it on the UI thread of the window, after the window is shown.
	/// </remarks>
	public static TaskbarProgressHandle CreateTaskbarProgress(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);
		return TaskbarProgressHandle.Create(window.EnsureNativeWindow());
	}

	/// <summary>Reads the bounds of the frame of a window in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The bounds of the window on screen when it is in the normal state, and the bounds it returns
	/// to when it is maximized or minimized.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Windows did not report the bounds of the window.</exception>
	/// <remarks>
	/// A window in the normal state that has no native handle yet gets one, created without showing the window, as
	/// <see cref="EnsureNativeWindow"/> does.
	/// </remarks>
	public static WindowBounds GetBounds(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (window.WindowState is WindowState.Normal)
			return WindowsInterop.GetWindowBounds(window.EnsureNativeWindow().Handle);

		Rect restore = window.RestoreBounds;
		DpiScale dpi = VisualTreeHelper.GetDpi(window);

		return new WindowBounds(
			X: (int)Math.Round(restore.X * dpi.DpiScaleX),
			Y: (int)Math.Round(restore.Y * dpi.DpiScaleY),
			Width: (int)Math.Round(restore.Width * dpi.DpiScaleX),
			Height: (int)Math.Round(restore.Height * dpi.DpiScaleY)
		);
	}

	/// <summary>Moves and sizes the window to the bounds it wants, kept on the monitors that exist now.</summary>
	/// <param name="window">The window.</param>
	/// <param name="wanted">The bounds the window wants, such as the bounds the host saved when it closed.</param>
	/// <param name="centerOver">
	/// The bounds of the window to center this one over, such as the owner of a dialog,
	/// or <see langword="null"/> to keep the position of <paramref name="wanted"/>.
	/// </param>
	/// <returns>
	/// The plan the window now follows. Its <see cref="WindowFitPlan.ScreenIndex"/> is the position of the monitor in the
	/// order in which Windows lists the monitors, which this package does not expose, so a host reads
	/// <see cref="WindowFitPlan.Bounds"/> and <see cref="WindowFitPlan.WasAdjusted"/> instead.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Windows did not report the bounds of the window, did not list the monitors, or did not move the window.
	/// </exception>
	/// <remarks>
	/// The minimum size is the <see cref="FrameworkElement.MinWidth"/> and <see cref="FrameworkElement.MinHeight"/> of the
	/// window, converted from device-independent units to pixels. The window state is not changed: a host that saved
	/// a maximized window sets <see cref="Window.WindowState"/> after this call. A window that has no native handle yet
	/// gets one, created without showing the window, as <see cref="EnsureNativeWindow"/> does.
	/// </remarks>
	public static WindowFitPlan FitToScreens(this Window window, WindowBounds wanted, WindowBounds? centerOver = null)
	{
		ArgumentNullException.ThrowIfNull(window);

		nint handle = window.EnsureNativeWindow().Handle;
		DpiScale dpi = VisualTreeHelper.GetDpi(window);

		WindowFitPlan plan = WindowFitPlanner.Plan(
			new WindowFitRequest
			{
				Bounds = wanted,
				Screens = WindowsInterop.GetScreens(),
				MinWidth = (int)Math.Ceiling(window.MinWidth * dpi.DpiScaleX),
				MinHeight = (int)Math.Ceiling(window.MinHeight * dpi.DpiScaleY),
				CenterOver = centerOver,
			}
		);

		WindowsInterop.SetWindowBounds(handle, plan.Bounds);

		return plan;
	}

	/// <summary>Reads the bounds of the working area of the screen under the mouse cursor, in the pixels of the virtual desktop.</summary>
	/// <returns>The working area, which excludes the taskbar, or <see langword="null"/> when Windows reports none.</returns>
	/// <remarks>
	/// This is the screen that WPF itself centers a window on for <see cref="WindowStartupLocation.CenterScreen"/>.
	/// </remarks>
	public static WindowBounds? GetCursorScreenWorkingArea() => WindowsInterop.GetCursorScreenWorkingArea();

	/// <summary>Names a native window, such as a WinForms form, as the owner of the window.</summary>
	/// <param name="window">The window, which is not shown yet.</param>
	/// <param name="owner">The owner, whose <see cref="NativeWindow.Kind"/> is <see cref="NativeWindowKind.Win32"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a Win32 window or has no handle.</exception>
	/// <remarks>
	/// The window then stays above its owner and minimizes with it, as for a WPF owner. A window that has a
	/// <see cref="Window.Owner"/> already is left to it, so set one or the other.
	/// </remarks>
	public static void SetOwner(this Window window, NativeWindow owner)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (owner.Kind is not NativeWindowKind.Win32 || owner.Handle == 0)
			throw new ArgumentException("The owner is not a Win32 window with a handle.", nameof(owner));

		new WindowInteropHelper(window).Owner = owner.Handle;
	}

	/// <summary>Returns the owner of a window that the user can see, whether it is a WPF window or a native one.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The owner, or <see langword="null"/> when the window has none or the owner is hidden.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// WPF parks a window that has no owner and no taskbar button under a hidden window of its own. That window is no
	/// owner of the user, so it is not returned.
	/// </remarks>
	public static NativeWindow? GetVisibleOwner(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		nint handle = window.Owner is { } wpfOwner ? new WindowInteropHelper(wpfOwner).Handle : new WindowInteropHelper(window).Owner;

		return WindowsInterop.IsVisible(handle) ? new NativeWindow(handle, NativeWindowKind.Win32) : null;
	}

	/// <summary>Reads the real bounds of the visible owner of a window in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The bounds of the owner on screen, which are those of its screen for a maximized owner, or <see langword="null"/>
	/// when the window has no visible owner or the owner is minimized.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public static WindowBounds? GetOwnerBounds(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		return window.GetVisibleOwner() is { } owner ? WindowsInterop.GetVisibleWindowBounds(owner.Handle) : null;
	}

	/// <summary>Centers the window over its visible owner, kept on the monitors that exist now.</summary>
	/// <param name="window">The window, whose size is final.</param>
	/// <returns>
	/// <see langword="true"/> when the window was centered; <see langword="false"/> when it has no usable owner, and then it
	/// stays where it is.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Windows did not report the bounds of the window, did not list the monitors, or did not move the window.
	/// </exception>
	/// <remarks>
	/// <see cref="WindowStartupLocation.CenterOwner"/> centers with the size the window has before it is shown and misses a
	/// native owner. A window that learns its size once it is on screen calls this again then.
	/// </remarks>
	public static bool TryCenterOverOwner(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (window.GetOwnerBounds() is not { } owner)
			return false;

		window.FitToScreens(window.GetBounds(), owner);

		return true;
	}

	/// <summary>Centers the window on the working area of the screen under the mouse cursor.</summary>
	/// <param name="window">The window, whose size is final.</param>
	/// <returns><see langword="true"/> when the window was centered; <see langword="false"/> when Windows reports no screen.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Windows did not report the bounds of the window, did not list the monitors, or did not move the window.
	/// </exception>
	public static bool TryCenterOnCursorScreen(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (GetCursorScreenWorkingArea() is not { } screen)
			return false;

		window.FitToScreens(window.GetBounds(), screen);

		return true;
	}
}
