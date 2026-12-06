using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Windowing.Avalonia;

/// <summary>
/// Fits an Avalonia <see cref="Window"/> to the screens that exist now, asks for the attention of the user and shows
/// progress on its taskbar button.
/// </summary>
/// <remarks>
/// <para>
/// The extensions work in the physical pixels of the virtual desktop, which is what <see cref="WindowBounds"/> holds,
/// so a host stores the bounds it reads with <see cref="GetBounds"/> and hands them back to <see cref="FitToScreens"/>
/// at the next start.
/// </para>
/// <para>
/// A window that is fitted before it is shown has no frame yet, so its size is the size of the client area;
/// the host sets <see cref="Window.WindowStartupLocation"/> to <see cref="WindowStartupLocation.Manual"/> so the fit
/// keeps the position.
/// </para>
/// </remarks>
public static class WindowExtensions
{
	// The bounds that each window had last in the normal state, which is what a window that is maximized or minimized returns to.
	private static readonly ConditionalWeakTable<Window, NormalBounds> s_normalBounds = [];

	/// <summary>Returns the native handle of a window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The handle and its window system, or <see langword="null"/> when the window has no native handle
	/// yet or the platform has none, as the headless platform.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public static NativeWindow? GetNativeWindow(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (window.TryGetPlatformHandle() is not { } handle)
			return null;

		NativeWindowKind kind = handle.HandleDescriptor switch
		{
			"HWND" => NativeWindowKind.Win32,
			"NSWindow" => NativeWindowKind.Cocoa,
			"XID" => NativeWindowKind.X11,
			_ => NativeWindowKind.Unknown,
		};

		return new NativeWindow(handle.Handle, kind);
	}

	/// <summary>Asks the desktop to mark the window as one that wants the attention of the user.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The request, which the caller disposes once the window has the user's attention; it is not in force for a window
	/// without a native handle or on a desktop that lets an application ask for none, such as Wayland.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Call it on the UI thread.
	/// </remarks>
	public static WindowAttentionHandle RequestAttention(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);
		return WindowAttentionHandle.Request(window.GetNativeWindow() ?? new NativeWindow(Handle: 0, NativeWindowKind.Unknown));
	}

	/// <summary>Creates the progress that the taskbar button of the window shows.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The handle, which the caller disposes when the window stops showing the progress; it is not shown for a window
	/// without a native handle or on a desktop that has no taskbar progress yet.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Call it on the UI thread, after the window is shown.
	/// </remarks>
	public static TaskbarProgressHandle CreateTaskbarProgress(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);
		return TaskbarProgressHandle.Create(window.GetNativeWindow() ?? new NativeWindow(Handle: 0, NativeWindowKind.Unknown));
	}

	/// <summary>Reads the bounds of the frame of a window in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The position of the window and the size of its frame, or of its client area when the window
	/// has no frame yet. A maximized, minimized or full-screen window returns the bounds it returns to, as the WPF
	/// adapter does.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Avalonia reports no restore bounds, so the adapter follows the position
	/// and the size of the window while it is in the normal state from the first call of <see cref="GetBounds"/>
	/// or <see cref="FitToScreens"/> on, and remembers what <see cref="FitToScreens"/> set. A window that is first read
	/// maximized has nothing to remember and returns its current frame.
	/// </remarks>
	public static WindowBounds GetBounds(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		NormalBounds remembered = GetOrCreateNormalBounds(window);

		if (window.WindowState is not WindowState.Normal && remembered.Value is { } normal)
			return normal;

		WindowBounds bounds = Measure(window);

		if (window.WindowState is WindowState.Normal)
			remembered.Value = bounds;

		return bounds;
	}

	/// <summary>Moves and sizes the window to the bounds it wants, kept on the screens that exist now.</summary>
	/// <param name="window">The window.</param>
	/// <param name="wanted">The bounds the window wants, such as the bounds the host saved when it closed.</param>
	/// <param name="centerOver">
	/// The bounds of the window to center this one over, such as the owner of a dialog,
	/// or <see langword="null"/> to keep the position of <paramref name="wanted"/>.
	/// </param>
	/// <returns>
	/// The plan the window now follows. Its <see cref="WindowFitPlan.ScreenIndex"/> is the position of the screen in
	/// <c>window.Screens.All</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The platform lists no screen.</exception>
	/// <remarks>
	/// The minimum size is the <c>MinWidth</c> and <c>MinHeight</c> of the window, converted from device-independent units
	/// to pixels. The window state is not changed: a host that saved a maximized window sets <see cref="Window.WindowState"/> after this call.
	/// </remarks>
	public static WindowFitPlan FitToScreens(this Window window, WindowBounds wanted, WindowBounds? centerOver = null)
	{
		ArgumentNullException.ThrowIfNull(window);

		double scaling = window.DesktopScaling;

		ScreenDescriptor[] screens =
		[
			.. window.Screens.All.Select(screen => new ScreenDescriptor(
				new WindowBounds(
					X: screen.WorkingArea.X,
					Y: screen.WorkingArea.Y,
					Width: screen.WorkingArea.Width,
					Height: screen.WorkingArea.Height
				),

				screen.IsPrimary
			)),
		];

		if (screens.Length == 0)
			throw new InvalidOperationException("The platform lists no screen.");

		WindowFitPlan plan = WindowFitPlanner.Plan(
			new WindowFitRequest
			{
				Bounds = wanted,
				Screens = screens,
				MinWidth = (int)Math.Ceiling(window.MinWidth * scaling),
				MinHeight = (int)Math.Ceiling(window.MinHeight * scaling),
				CenterOver = centerOver,
			}
		);

		// The frame adds to the client area what the title bar and the borders take, which is nothing until the window is shown.
		Size frame = window.FrameSize is { } outer ? outer - window.ClientSize : default;

		window.Position = new PixelPoint(plan.Bounds.X, plan.Bounds.Y);
		window.Width = Math.Max(0, (plan.Bounds.Width / scaling) - frame.Width);
		window.Height = Math.Max(0, (plan.Bounds.Height / scaling) - frame.Height);

		GetOrCreateNormalBounds(window).Value = plan.Bounds;

		return plan;
	}

	/// <summary>Reads the real bounds of the owner of a window in the pixels of the virtual desktop.</summary>
	/// <param name="window">The window.</param>
	/// <returns>
	/// The frame of the owner as it is on screen, which is that of its screen for a maximized owner, or
	/// <see langword="null"/> when the window has no owner that is a visible, unminimized <see cref="Window"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	public static WindowBounds? GetOwnerBounds(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		return window.Owner is Window { IsVisible: true, WindowState: not WindowState.Minimized } owner ? Measure(owner) : null;
	}

	/// <summary>Centers the window over its owner, kept on the screens that exist now.</summary>
	/// <param name="window">The window, whose size is final.</param>
	/// <returns>
	/// <see langword="true"/> when the window was centered; <see langword="false"/> when it has no usable owner, and then it
	/// stays where it is.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="window"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The platform lists no screen.</exception>
	/// <remarks>
	/// <see cref="WindowStartupLocation.CenterOwner"/> centers with the size the window has before it is shown. A window
	/// that learns its size once it is on screen calls this again then.
	/// </remarks>
	public static bool TryCenterOverOwner(this Window window)
	{
		ArgumentNullException.ThrowIfNull(window);

		if (window.GetOwnerBounds() is not { } owner)
			return false;

		window.FitToScreens(window.GetBounds(), owner);

		return true;
	}

	private static NormalBounds GetOrCreateNormalBounds(Window window) => s_normalBounds.GetValue(window, static created => new NormalBounds(created));

	private static WindowBounds Measure(Window window)
	{
		Size size = window.FrameSize ?? window.ClientSize;
		double scaling = window.DesktopScaling;

		return new WindowBounds(
			X: window.Position.X,
			Y: window.Position.Y,
			Width: (int)Math.Round(size.Width * scaling),
			Height: (int)Math.Round(size.Height * scaling)
		);
	}

	// The bounds of a window in the normal state. The window reports a move or a resize before it reports that it was maximized, so the read waits
	// until the events of that change ran, and a window that is no longer normal keeps the bounds it had.
	private sealed class NormalBounds
	{
		private readonly Window _window;

		private bool _isReadPending;

		internal NormalBounds(Window window)
		{
			_window = window;

			window.PositionChanged += (_, _) => ScheduleRead();
			window.Resized += (_, _) => ScheduleRead();
		}

		internal WindowBounds? Value { get; set; }

		private void ScheduleRead()
		{
			if (_isReadPending)
				return;

			_isReadPending = true;

			Dispatcher.UIThread.Post(
				() =>
				{
					_isReadPending = false;

					if (_window.WindowState is WindowState.Normal)
						Value = Measure(_window);
				},

				DispatcherPriority.Background
			);
		}
	}
}
