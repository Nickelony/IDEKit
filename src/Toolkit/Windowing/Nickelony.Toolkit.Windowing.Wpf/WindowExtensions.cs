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
	private const int MaxCenteringPasses = 3;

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
	/// or <see langword="null"/> to keep the position of <paramref name="wanted"/>. The rectangle of the window is centered, which
	/// counts the invisible resize borders of a system frame, so <see cref="TryCenterOverOwner"/> is the call that centers the frame that
	/// the user sees.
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

		// A plan that leaves the size of the window as it is only moves it.
		WindowBounds current = WindowsInterop.GetWindowBounds(handle);

		WindowsInterop.SetWindowBounds(handle, plan.Bounds, keepsSize: plan.Bounds.Width == current.Width && plan.Bounds.Height == current.Height);

		return plan;
	}

	/// <summary>Reads the bounds of the working area of the screen under the mouse cursor, in the pixels of the virtual desktop.</summary>
	/// <returns>The working area, which excludes the taskbar, or <see langword="null"/> when Windows reports none.</returns>
	/// <remarks>
	/// This is the screen that WPF itself centers a window on for <see cref="WindowStartupLocation.CenterScreen"/> when the window has
	/// no owner; with an owner, WPF centers on the screen of the owner, which <see cref="TryCenterOnOwnerScreen"/> does.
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

	/// <summary>Reads the frame that the user sees of the visible owner of a window, in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The frame of the owner that the user sees, or <see langword="null"/> when the window has no visible owner or the owner is
	/// minimized.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The owner is a WPF window or a native one. The frame is the rectangle of the owner on screen, without the invisible resize
	/// borders that the system frame of a window adds to the rectangle, so a maximized owner reports the part of its screen that it
	/// fills, not the bounds it restores to. A process that is not per-monitor DPI aware gets the rectangle of the owner, borders included,
	/// where the system reports the frame in pixels other than the rectangle. <see cref="GetBounds"/> returns the rectangle of a window,
	/// so passing both to <see cref="FitToScreens"/> centers a rectangle on a frame, which leaves a window with the system frame a few
	/// pixels off; <see cref="TryCenterOverOwner"/> corrects for the borders of the window too.
	/// </remarks>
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
	/// <para>
	/// <see cref="WindowStartupLocation.CenterOwner"/> centers with the size the window has before it is shown and misses a
	/// native owner. A window that learns its size once it is on screen calls this again then.
	/// </para>
	/// <para>
	/// The frame that the user sees of the window is centered on the frame of the owner, whether the owner is a WPF window, a native
	/// window or a maximized one, and the window stays on the working area of the monitor. The work is done in the pixels of the virtual
	/// desktop, so an owner on a monitor of another scale than the window needs no conversion. A window that Windows resizes on its way
	/// to a monitor of another scale is centered again with the size it has there. The call reads and moves in physical pixels whatever
	/// the DPI awareness of the process, for as long as it runs. A window that Windows moves to a monitor of another scale keeps its
	/// logical size, in a process that is not per-monitor aware too. The minimum size of the window is converted with the DPI that WPF
	/// reports for it, which in such a process is that of the system, so on a scaled monitor it can be smaller than the window shows.
	/// </para>
	/// </remarks>
	public static bool TryCenterOverOwner(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		return TryCenterOver(new WindowPlacement(window, static candidate => candidate.GetOwnerBounds()));
	}

	/// <summary>Centers the window on the working area of the screen under the mouse cursor.</summary>
	/// <param name="window">The window, whose size is final.</param>
	/// <returns><see langword="true"/> when the window was centered; <see langword="false"/> when Windows reports no screen.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Windows did not report the bounds of the window, did not list the monitors, or did not move the window.
	/// </exception>
	/// <remarks>
	/// The frame that the user sees of the window is centered, and a window that Windows resizes on its way to a screen of another
	/// scale is centered again with the size it has there, as <see cref="TryCenterOverOwner"/> does.
	/// </remarks>
	public static bool TryCenterOnCursorScreen(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		return TryCenterOver(new WindowPlacement(window, static _ => GetCursorScreenWorkingArea()));
	}

	/// <summary>Centers the window on the working area of the screen that its visible owner is on.</summary>
	/// <param name="window">The window, whose size is final.</param>
	/// <returns>
	/// <see langword="true"/> when the window was centered; <see langword="false"/> when it has no visible owner, and then it
	/// stays where it is.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Windows did not report the bounds of the window, did not list the monitors, or did not move the window.
	/// </exception>
	/// <remarks>
	/// This is where WPF centers a window that has an owner for <see cref="WindowStartupLocation.CenterScreen"/>. The owner may be a WPF
	/// window or a native one, and a minimized owner counts, because it still belongs to a screen. The frame that the user sees of the
	/// window is centered, as <see cref="TryCenterOverOwner"/> does.
	/// </remarks>
	public static bool TryCenterOnOwnerScreen(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		return TryCenterOver(
			new WindowPlacement(
				window,
				static candidate => candidate.GetVisibleOwner() is { } owner ? WindowsInterop.GetWindowScreenWorkingArea(owner.Handle) : null
			)
		);
	}

	// Moving a per-monitor aware window onto a monitor of another scale makes Windows resize it, so the first move centers the old size and the
	// next one the new size. The target is read again for each pass, because the monitor of the owner may have changed in the meantime.
	internal static bool TryCenterOver(IWindowPlacement placement)
	{
		using WindowsInterop.PhysicalPixelsScope scope = WindowsInterop.EnterPhysicalPixels();

		bool isCentered = false;

		for (int pass = 0; pass < MaxCenteringPasses; pass++)
		{
			if (placement.GetTarget() is not { } target)
				return isCentered;

			WindowBounds wanted = placement.GetBounds();

			// The planner centers the rectangle, which counts the invisible resize borders of the system frame.
			WindowFitPlan plan = placement.Fit(wanted, OffsetByFrame(target, rectangle: wanted, frame: placement.GetFrame()));

			isCentered = true;

			WindowBounds placed = placement.GetBounds();

			if (placed.Width == plan.Bounds.Width && placed.Height == plan.Bounds.Height)
				return true;
		}

		return true;
	}

	// Moves the target by how far the center of the rectangle of the window lies from the center of the frame that the user sees, so the
	// planner, which centers the rectangle, puts the frame at the center of the target.
	private static WindowBounds OffsetByFrame(WindowBounds target, WindowBounds rectangle, WindowBounds frame)
	{
		int offsetX = ((2 * rectangle.X) + rectangle.Width - (2 * frame.X) - frame.Width) / 2;
		int offsetY = ((2 * rectangle.Y) + rectangle.Height - (2 * frame.Y) - frame.Height) / 2;

		return target with { X = target.X + offsetX, Y = target.Y + offsetY };
	}
}
