using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Nickelony.Toolkit.Windowing;
using Nickelony.Toolkit.Windowing.Wpf;
using Form = System.Windows.Forms.Form;
using FormBorderStyle = System.Windows.Forms.FormBorderStyle;
using FormStartPosition = System.Windows.Forms.FormStartPosition;
using FormWindowState = System.Windows.Forms.FormWindowState;
using Screen = System.Windows.Forms.Screen;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

/// <summary>
/// Verifies where the window of a modal opens: the frame that the user sees of the dialog is centered on the frame of its owner, whether
/// the owner is a WPF window, a native one or a maximized one, and the dialog stays on the working area of the monitor. Every frame is read
/// in the pixels of the virtual desktop, from the window system, and the owners are placed on the primary monitor.
/// </summary>
[STATestClass]
public sealed class ModalWindowCenteringTests
{
	// The system frame of a window has invisible resize borders of a few pixels that the rectangle of the window counts, so a dialog that is
	// centered by rectangles sits several pixels off the center of a owner whose frame has none.
	private const int Tolerance = 2;

	private const int ExtendedFrameBounds = 9;

	/// <summary>The kind of window that owns the dialog.</summary>
	public enum OwnerKind
	{
		/// <summary>A WPF window with the system frame.</summary>
		Wpf,

		/// <summary>A WPF window that has no frame, as one that a style draws itself.</summary>
		WpfBorderless,

		/// <summary>A WinForms form with the system frame, known to the dialog by its handle only.</summary>
		Native,

		/// <summary>A WinForms form without a frame, known to the dialog by its handle only.</summary>
		NativeBorderless,
	}

	[TestMethod]
	[DataRow(OwnerKind.Wpf, false)]
	[DataRow(OwnerKind.Wpf, true)]
	[DataRow(OwnerKind.WpfBorderless, false)]
	[DataRow(OwnerKind.WpfBorderless, true)]
	[DataRow(OwnerKind.Native, false)]
	[DataRow(OwnerKind.Native, true)]
	[DataRow(OwnerKind.NativeBorderless, false)]
	[DataRow(OwnerKind.NativeBorderless, true)]
	public void ADialog_IsCenteredOverTheFrameOfItsOwner(OwnerKind kind, bool isOwnerMaximized)
	{
		using OwnerScope owner = OwnerScope.Open(kind, isOwnerMaximized, new Rect(0.15, 0.1, 0.4, 0.35));

		Frames frames = ShowDialog(owner, new ModalOptions(), new Border { Width = 320.0, Height = 180.0 });

		Assert.IsFalse(owner.IsMinimized);
		AssertCentered(frames.Dialog, frames.Owner, $"{kind}, maximized: {isOwnerMaximized}");
	}

	[TestMethod]
	public void ADialogLargerThanItsOwner_StaysInsideTheWorkAreaOfTheMonitor()
	{
		Rectangle work = PrimaryWorkArea();

		// The owner sits in the bottom-right corner of the monitor, so the dialog would run off the monitor if it were centered as it is.
		using OwnerScope owner = OwnerScope.Open(OwnerKind.Wpf, isMaximized: false, new Rect(0.82, 0.8, 0.15, 0.15));

		Frames frames = ShowDialog(owner, new ModalOptions(), new Border { Width = 900.0, Height = 600.0 });

		Rectangle dialog = frames.DialogRectangle;

		Assert.IsTrue(dialog.Left >= work.Left && dialog.Top >= work.Top, $"The dialog {dialog} starts inside the work area {work}.");
		Assert.IsTrue(dialog.Right <= work.Right && dialog.Bottom <= work.Bottom, $"The dialog {dialog} ends inside the work area {work}.");
		Assert.IsTrue(dialog.Width >= 900 && dialog.Height >= 600, $"The dialog {dialog} keeps the size of its content.");
	}

	[TestMethod]
	public void ADialogOfAMinimizedOwner_IsCenteredOnTheMonitorOfTheOwner()
	{
		using OwnerScope owner = OwnerScope.Open(OwnerKind.Wpf, isMaximized: false, new Rect(0.15, 0.1, 0.4, 0.35));

		owner.Minimize();

		Frames frames = ShowDialog(owner, new ModalOptions(), new Border { Width = 320.0, Height = 180.0 });

		Assert.IsTrue(owner.IsMinimized);

		// The owner is on the primary monitor, and the cursor may be on another one: the dialog follows the app, not the cursor.
		AssertCentered(frames.Dialog, PrimaryWorkArea(), "a minimized owner");
	}

	[TestMethod]
	[DataRow(WindowStartupLocation.CenterScreen)]
	[DataRow(WindowStartupLocation.CenterOwner)]
	public void ADialogOfAVisibleOwner_OpensOnTheMonitorOfTheOwner_NotUnderTheCursor(WindowStartupLocation location)
	{
		// The owner sits on a monitor that the cursor is not on, which a layout of one monitor or the cursor over every monitor cannot give.
		System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
		Screen? other = Screen.AllScreens.FirstOrDefault(screen => !screen.WorkingArea.Contains(cursor));

		if (other is null)
			Assert.Inconclusive("The test needs a monitor that the mouse cursor is not on.");

		Rectangle work = other.WorkingArea;

		using OwnerScope owner = OwnerScope.Open(OwnerKind.Wpf, isMaximized: false, new Rect(0.3, 0.3, 0.3, 0.3), work);

		Frames frames = ShowDialog(
			owner,
			new ModalOptions { WindowStartupLocation = location },
			new Border { Width = 320.0, Height = 180.0 },
			readFrames: false
		);

		// A monitor of another scale than the test process reports other pixels for the frame, so only the rectangle of the dialog is read; its
		// center is the center of the frame to a few pixels.
		Rectangle dialog = frames.DialogRectangle;

		Assert.IsTrue(work.Contains(dialog), $"The dialog {dialog} lies on the work area {work} of the monitor of its owner.");

		if (location == WindowStartupLocation.CenterScreen)
		{
			Assert.IsLessThanOrEqualTo(10, Math.Abs(CenterX(dialog) - (work.Left + (work.Width / 2.0))), $"Horizontal center of {dialog} on {work}.");
			Assert.IsLessThanOrEqualTo(10, Math.Abs(CenterY(dialog) - (work.Top + (work.Height / 2.0))), $"Vertical center of {dialog} on {work}.");
		}
	}

	[TestMethod]
	public void ADialogWithoutAnOwner_IsCenteredOnTheWorkAreaUnderTheCursor()
	{
		Frames frames = ShowDialog(owner: null, new ModalOptions(), new Border { Width = 320.0, Height = 180.0 });

		WindowBounds area = WindowExtensions.GetCursorScreenWorkingArea() ?? throw new InvalidOperationException("No screen.");

		AssertCentered(frames.Dialog, new Rectangle(area.X, area.Y, area.Width, area.Height), "no owner");
	}

	private static Rectangle PrimaryWorkArea() => Screen.PrimaryScreen?.WorkingArea ?? throw new InvalidOperationException("No primary screen.");

	private static void AssertCentered(Rectangle dialog, Rectangle owner, string description)
	{
		Assert.IsLessThanOrEqualTo(Tolerance, Math.Abs(CenterX(dialog) - CenterX(owner)), $"Horizontal offset, {description}: dialog {dialog}, owner {owner}.");
		Assert.IsLessThanOrEqualTo(Tolerance, Math.Abs(CenterY(dialog) - CenterY(owner)), $"Vertical offset, {description}: dialog {dialog}, owner {owner}.");
	}

	private static double CenterX(Rectangle frame) => frame.Left + (frame.Width / 2.0);

	private static double CenterY(Rectangle frame) => frame.Top + (frame.Height / 2.0);

	/// <summary>
	/// Shows the dialog, which blocks, and reads the frames of the dialog and of its owner from a queued action that closes the dialog again.
	/// </summary>
	private static Frames ShowDialog(OwnerScope? owner, ModalOptions options, object content, bool readFrames = true)
	{
		Frames? frames = null;
		Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

		_ = dispatcher.BeginInvoke(
			DispatcherPriority.ApplicationIdle,

			() =>
			{
				ModalWindow box = PresentationSource
					.CurrentSources.OfType<PresentationSource>()
					.Select(source => source.RootVisual)
					.OfType<ModalWindow>()
					.Single();

				nint handle = new WindowInteropHelper(box).Handle;

				frames = readFrames
					? new Frames(VisibleFrame(handle), owner is null || owner.IsMinimized ? default : VisibleFrame(owner.Handle), WindowRectangle(handle))
					: new Frames(default, default, WindowRectangle(handle));
				box.Close();
			}
		);

		var session = new ModalSession<int>(dismissedResult: 0);

		try
		{
			_ = ModalPresenter.Show(
				owner?.Wpf,
				content,
				session,
				caption: "Dialog",
				options with
				{
					NativeOwner = owner?.Wpf is null && owner is not null ? new NativeWindow(owner.Handle, NativeWindowKind.Win32) : null,
				}
			);
		}
		catch (Win32Exception exception)
		{
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
		}

		return frames ?? throw new InvalidOperationException("The queued action did not run.");
	}

	// The frame that the user sees. The window system reports it in physical pixels and the rectangle in those of the awareness of the test
	// process, so a frame outside the rectangle comes from a monitor of another scale, which the test does not measure.
	private static Rectangle VisibleFrame(nint window)
	{
		Rectangle rectangle = WindowRectangle(window);

		if (DwmGetWindowAttribute(window, ExtendedFrameBounds, out NativeRectangle frame, Marshal.SizeOf<NativeRectangle>()) != 0)
			return rectangle;

		var visible = Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);

		if (!rectangle.Contains(visible))
			Assert.Inconclusive($"The window is on a monitor whose scale the test process does not share: frame {visible}, rectangle {rectangle}.");

		return visible;
	}

	private static Rectangle WindowRectangle(nint window)
	{
		Assert.IsTrue(GetWindowRect(window, out NativeRectangle rectangle));

		return Rectangle.FromLTRB(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetWindowRect(nint window, out NativeRectangle rectangle);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRectangle value, int size);

	/// <summary>What a test reads from the open dialog and its owner, in pixels of the virtual desktop.</summary>
	private readonly record struct Frames(Rectangle Dialog, Rectangle Owner, Rectangle DialogRectangle);

	/// <summary>A rectangle in pixels, as the window system reports it.</summary>
	[StructLayout(LayoutKind.Sequential)]
	private readonly record struct NativeRectangle(int Left, int Top, int Right, int Bottom);

	/// <summary>A rectangle of pixels, kept apart from the WPF rectangle of the same name.</summary>
	private readonly record struct Rectangle(int Left, int Top, int Width, int Height)
	{
		public int Right => Left + Width;

		public int Bottom => Top + Height;

		public bool Contains(Rectangle other) => other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

		public static Rectangle FromLTRB(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);

		public static implicit operator Rectangle(System.Drawing.Rectangle value) => new(value.Left, value.Top, value.Width, value.Height);
	}

	/// <summary>An owner of a dialog that is shown without taking the focus, and closed again.</summary>
	private sealed class OwnerScope : IDisposable
	{
		private readonly Func<bool> _isMinimized;
		private readonly Action _minimize;
		private readonly Action _close;

		private OwnerScope(Window? wpf, nint handle, Func<bool> isMinimized, Action minimize, Action close)
		{
			Wpf = wpf;
			Handle = handle;
			_isMinimized = isMinimized;
			_minimize = minimize;
			_close = close;
		}

		/// <summary>Gets the WPF owner, or <see langword="null"/> for a native one.</summary>
		public Window? Wpf { get; }

		/// <summary>Gets the handle of the owner.</summary>
		public nint Handle { get; }

		/// <summary>Gets whether the owner is minimized.</summary>
		public bool IsMinimized => _isMinimized();

		/// <summary>Shows an owner in the given part of a working area, as fractions of it; the primary one unless the test names another.</summary>
		public static OwnerScope Open(OwnerKind kind, bool isMaximized, Rect part, Rectangle? area = null)
		{
			Rectangle work = area ?? PrimaryWorkArea();
			var bounds = new Rectangle(
				work.Left + (int)(work.Width * part.X),
				work.Top + (int)(work.Height * part.Y),
				(int)(work.Width * part.Width),
				(int)(work.Height * part.Height)
			);

			bool hasFrame = kind is OwnerKind.Wpf or OwnerKind.Native;

			try
			{
				if (kind is OwnerKind.Wpf or OwnerKind.WpfBorderless)
				{
					var window = new Window
					{
						Title = "Owner",
						WindowStyle = hasFrame ? WindowStyle.SingleBorderWindow : WindowStyle.None,
						ShowActivated = false,
						ShowInTaskbar = false,
						WindowStartupLocation = WindowStartupLocation.Manual,
					};

					window.Show();
					_ = window.FitToScreens(new WindowBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height));

					if (isMaximized)
						window.WindowState = WindowState.Maximized;

					Settle(window.Dispatcher);

					return new OwnerScope(
						window,
						new WindowInteropHelper(window).Handle,
						() => window.WindowState == WindowState.Minimized,
						() => window.WindowState = WindowState.Minimized,
						window.Close
					);
				}

				var form = new NoActivateForm
				{
					Text = "Owner",
					FormBorderStyle = hasFrame ? FormBorderStyle.Sizable : FormBorderStyle.None,
					StartPosition = FormStartPosition.Manual,
					Bounds = new System.Drawing.Rectangle(bounds.Left, bounds.Top, bounds.Width, bounds.Height),
					ShowInTaskbar = false,
				};

				form.Show();

				if (isMaximized)
					form.WindowState = FormWindowState.Maximized;

				Settle(Dispatcher.CurrentDispatcher);

				return new OwnerScope(
					wpf: null,
					form.Handle,
					() => form.WindowState == FormWindowState.Minimized,
					() => form.WindowState = FormWindowState.Minimized,
					form.Dispose
				);
			}
			catch (Win32Exception exception)
			{
				Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
				throw;
			}
		}

		/// <summary>Minimizes the owner.</summary>
		public void Minimize()
		{
			_minimize();

			Settle(Dispatcher.CurrentDispatcher);
		}

		/// <inheritdoc/>
		public void Dispose() => _close();

		private static void Settle(Dispatcher dispatcher) => dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
	}

	/// <summary>A form that opens without taking the focus, so a test never moves the foreground.</summary>
	private sealed class NoActivateForm : Form
	{
		protected override bool ShowWithoutActivation => true;
	}
}
