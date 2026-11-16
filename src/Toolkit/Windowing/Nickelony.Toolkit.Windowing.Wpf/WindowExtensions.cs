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
	public static NativeWindow GetNativeWindow(this Window window)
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
		return WindowAttentionHandle.Request(window.GetNativeWindow());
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
		return TaskbarProgressHandle.Create(window.GetNativeWindow());
	}

	/// <summary>Reads the bounds of the frame of a window in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The bounds of the window on screen when it is in the normal state, and the bounds it returns
	/// to when it is maximized or minimized.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public static WindowBounds GetBounds(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (window.WindowState is WindowState.Normal)
			return WindowsInterop.GetWindowBounds(window.GetNativeWindow().Handle);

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
	/// <returns>The plan the window now follows.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The minimum size of the window is its <see cref="FrameworkElement.MinWidth"/>
	/// and <see cref="FrameworkElement.MinHeight"/> in pixels. The window state is not changed: a host that saved
	/// a maximized window sets <see cref="Window.WindowState"/> after this call.
	/// </remarks>
	public static WindowFitPlan FitToScreens(this Window window, WindowBounds wanted, WindowBounds? centerOver = null)
	{
		ArgumentNullException.ThrowIfNull(window);

		nint handle = window.GetNativeWindow().Handle;
		DpiScale dpi = VisualTreeHelper.GetDpi(window);

		WindowFitPlan plan = WindowFitPlanner.Plan(
			new WindowFitRequest
			{
				Bounds = wanted,
				Screens = WindowsInterop.GetScreens(),
				MinimumWidth = (int)Math.Ceiling(window.MinWidth * dpi.DpiScaleX),
				MinimumHeight = (int)Math.Ceiling(window.MinHeight * dpi.DpiScaleY),
				CenterOver = centerOver,
			}
		);

		WindowsInterop.SetWindowBounds(handle, plan.Bounds);

		return plan;
	}
}
