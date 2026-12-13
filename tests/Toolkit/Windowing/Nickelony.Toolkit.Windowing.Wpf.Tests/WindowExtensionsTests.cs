using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Nickelony.Toolkit.Windowing.Wpf.Tests;

/// <summary>
/// Verifies the WPF window extensions against a real window, which needs an interactive window station.
/// </summary>
[STATestClass]
public sealed class WindowExtensionsTests
{
	// DWMWA_EXTENDED_FRAME_BOUNDS: the frame that the user sees, without the invisible resize borders.
	private const int ExtendedFrameBounds = 9;

	// DPI_AWARENESS_CONTEXT_SYSTEM_AWARE.
	private const nint SystemAware = -2;

	private static Window NewWindow()
	{
		return new()
		{
			Width = 400,
			Height = 300,
			ShowActivated = false,
			ShowInTaskbar = false,
			WindowStyle = WindowStyle.None,
			WindowStartupLocation = WindowStartupLocation.Manual,
		};
	}

	private static void RunOnWindow(Action<Window> body)
	{
		Window window = NewWindow();

		try
		{
			window.Show();
			body(window);
		}
		catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			Assert.Inconclusive($"The session has no interactive window station: {exception.Message}");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void EnsureNativeWindow_ReturnsTheWin32HandleOfTheWindow()
	{
		RunOnWindow(window =>
		{
			NativeWindow native = window.EnsureNativeWindow();

			Assert.AreEqual(NativeWindowKind.Win32, native.Kind);
			Assert.AreEqual(new WindowInteropHelper(window).Handle, native.Handle);
		});
	}

	[TestMethod]
	public void GetBoundsAndFitToScreens_OfAWindowThatWasNeverShown_CreateTheNativeHandle()
	{
		Window read = NewWindow();
		Window fitted = NewWindow();

		try
		{
			Assert.AreEqual((nint)0, new WindowInteropHelper(read).Handle);
			Assert.AreEqual((nint)0, new WindowInteropHelper(fitted).Handle);

			_ = read.GetBounds();
			_ = fitted.FitToScreens(new WindowBounds(X: 100, Y: 100, Width: 400, Height: 300));

			Assert.AreNotEqual((nint)0, new WindowInteropHelper(read).Handle);
			Assert.AreNotEqual((nint)0, new WindowInteropHelper(fitted).Handle);
			Assert.IsFalse(read.IsVisible);
		}
		catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			Assert.Inconclusive($"The session has no interactive window station: {exception.Message}");
		}
		finally
		{
			read.Close();
			fitted.Close();
		}
	}

	[TestMethod]
	public void FitToScreens_OfBoundsOnNoScreen_MovesTheWindowOntoAScreen()
	{
		RunOnWindow(window =>
		{
			WindowFitPlan plan = window.FitToScreens(new WindowBounds(X: -90000, Y: -90000, Width: 400, Height: 300));

			WindowBounds bounds = window.GetBounds();

			Assert.IsTrue(plan.WasAdjusted);
			Assert.AreEqual(plan.Bounds, bounds);
			Assert.IsTrue(bounds.X > -90000 && bounds.Y > -90000);
		});
	}

	[TestMethod]
	public void FitToScreens_OfBoundsOnAScreen_PlacesTheWindowThere()
	{
		RunOnWindow(window =>
		{
			WindowBounds before = window.GetBounds();

			WindowFitPlan plan = window.FitToScreens(before);

			Assert.IsFalse(plan.WasAdjusted);
			Assert.AreEqual(before, window.GetBounds());
		});
	}

	[TestMethod]
	public void GetBounds_OfAMinimizedWindow_ReturnsTheBoundsItReturnsTo()
	{
		RunOnWindow(window =>
		{
			WindowBounds normal = window.GetBounds();

			window.WindowState = WindowState.Minimized;

			WindowBounds minimized = window.GetBounds();

			Assert.IsTrue(Math.Abs(minimized.Width - normal.Width) <= 2 && Math.Abs(minimized.Height - normal.Height) <= 2);
			Assert.IsTrue(minimized.X > -30000);
		});
	}

	[TestMethod]
	public void RequestAttention_FlashesTheTaskbarButtonUntilItIsDisposed()
	{
		RunOnWindow(window =>
		{
			using WindowAttentionHandle request = window.RequestAttention();
			Assert.IsTrue(request.IsInForce);
		});
	}

	[TestMethod]
	public void CreateTaskbarProgress_OfAShownWindow_IsShownUntilItIsDisposed()
	{
		RunOnWindow(window =>
		{
			TaskbarProgressHandle progress = window.CreateTaskbarProgress();

			progress.Set(TaskbarProgressState.Normal, 0.5);
			Assert.IsTrue(progress.IsShown);

			progress.Dispose();
			Assert.IsFalse(progress.IsShown);
		});
	}

	[TestMethod]
	public void GetVisibleOwner_OfAWindowWithAWpfOwner_ReturnsItsHandle()
	{
		RunOnWindow(owner =>
		{
			Window dialog = NewWindow();
			dialog.Owner = owner;

			Assert.AreEqual(owner.EnsureNativeWindow(), dialog.GetVisibleOwner());
		});
	}

	[TestMethod]
	public void GetVisibleOwner_OfAWindowWithANativeOwner_ReturnsIt()
	{
		RunOnWindow(owner =>
		{
			Window dialog = NewWindow();
			dialog.SetOwner(owner.EnsureNativeWindow());

			Assert.AreEqual(owner.EnsureNativeWindow(), dialog.GetVisibleOwner());
		});
	}

	[TestMethod]
	public void GetVisibleOwner_OfAWindowWithoutAnOwner_ReturnsNull()
	{
		Window dialog = NewWindow();

		Assert.IsNull(dialog.GetVisibleOwner());
		Assert.IsNull(dialog.GetOwnerBounds());
		Assert.IsFalse(dialog.TryCenterOverOwner());
		Assert.IsFalse(dialog.TryCenterOnOwnerScreen());
	}

	[TestMethod]
	public void SetOwner_OfANonWin32Owner_Throws()
	{
		Window dialog = NewWindow();

		Assert.ThrowsExactly<ArgumentException>(() => dialog.SetOwner(new NativeWindow(Handle: 1, NativeWindowKind.X11)));
		Assert.ThrowsExactly<ArgumentException>(() => dialog.SetOwner(new NativeWindow(Handle: 0, NativeWindowKind.Win32)));
	}

	[TestMethod]
	public void TryCenterOverOwner_CentersTheWindowOnTheBoundsOfTheOwner()
	{
		RunOnWindow(owner =>
		{
			owner.FitToScreens(new WindowBounds(X: 100, Y: 100, Width: 800, Height: 600));
			Window dialog = NewWindow();
			dialog.Owner = owner;
			dialog.Show();

			try
			{
				Assert.IsTrue(dialog.TryCenterOverOwner());

				WindowBounds ownerBounds = owner.GetBounds();
				WindowBounds dialogBounds = dialog.GetBounds();

				Assert.AreEqual(ownerBounds.X + (ownerBounds.Width / 2), dialogBounds.X + (dialogBounds.Width / 2), 2);
				Assert.AreEqual(ownerBounds.Y + (ownerBounds.Height / 2), dialogBounds.Y + (dialogBounds.Height / 2), 2);
			}
			finally
			{
				dialog.Close();
			}
		});
	}

	[TestMethod]
	public void GetOwnerBounds_OfAMaximizedOwner_ReturnsTheBoundsOfItsScreen()
	{
		RunOnWindow(owner =>
		{
			owner.WindowStyle = WindowStyle.SingleBorderWindow;
			owner.WindowState = WindowState.Maximized;
			Window dialog = NewWindow();
			dialog.Owner = owner;

			WindowBounds? bounds = dialog.GetOwnerBounds();

			Assert.IsNotNull(bounds);
			Assert.IsTrue(bounds.Value.Width >= owner.GetBounds().Width);
		});
	}

	[TestMethod]
	public void GetOwnerBounds_OfAnOwnerWithTheSystemFrame_LeavesOutItsInvisibleResizeBorders()
	{
		RunOnWindow(owner =>
		{
			owner.WindowStyle = WindowStyle.SingleBorderWindow;
			owner.FitToScreens(new WindowBounds(X: 100, Y: 100, Width: 500, Height: 400));

			Window dialog = NewWindow();
			dialog.Owner = owner;

			try
			{
				WindowBounds rectangle = owner.GetBounds();

				// The system frame of a window has invisible resize borders on its left, right and bottom edges, which the rectangle counts
				// and the compositor leaves out.
				WindowBounds visible = ReadVisibleFrame(owner.EnsureNativeWindow().Handle);

				if (visible == rectangle || visible.X < rectangle.X || visible.Right > rectangle.Right)
					Assert.Inconclusive("The process does not share the pixels of the window system, which the invisible borders are measured in.");

				Assert.AreEqual(visible, dialog.GetOwnerBounds());
			}
			finally
			{
				dialog.Close();
			}
		});
	}

	[TestMethod]
	public void TryCenterOnOwnerScreen_CentersTheWindowOnTheWorkingAreaOfTheScreenOfItsOwner()
	{
		RunOnWindow(owner =>
		{
			owner.FitToScreens(new WindowBounds(X: 100, Y: 100, Width: 500, Height: 400));

			Window dialog = NewWindow();
			dialog.Owner = owner;
			dialog.Show();

			try
			{
				WindowBounds area =
					WindowsInterop.GetWindowScreenWorkingArea(owner.EnsureNativeWindow().Handle) ?? throw new InvalidOperationException("The owner is on no screen.");

				Assert.IsTrue(dialog.TryCenterOnOwnerScreen());

				// The frame that the user sees is centered, and the rectangle of a window with a resize border counts a few pixels more.
				WindowBounds bounds = ReadVisibleFrame(dialog.EnsureNativeWindow().Handle);

				Assert.AreEqual(area.X + (area.Width / 2), bounds.X + (bounds.Width / 2), 2);
				Assert.AreEqual(area.Y + (area.Height / 2), bounds.Y + (bounds.Height / 2), 2);
			}
			finally
			{
				dialog.Close();
			}
		});
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TryCenterOverOwner_OfAWindowOnAMonitorOfAnotherScale_KeepsItsLogicalSize_AndCentersTheFrame(bool ownerOnTheLargerScale)
	{
		// The windows are system aware, as the windows of a WPF project with no manifest are: Windows scales them for a monitor of another
		// scale, and keeps their physical size when a call moves them there with a size.
		nint previous = SetThreadDpiAwarenessContext(SystemAware);

		try
		{
			IReadOnlyList<ScreenDescriptor> logical = WindowsInterop.GetScreens();
			IReadOnlyList<ScreenDescriptor> physical;

			using (WindowsInterop.EnterPhysicalPixels())
				physical = WindowsInterop.GetScreens();

			double[] scales = [.. logical.Select((screen, index) => (double)physical[index].WorkingArea.Width / screen.WorkingArea.Width)];

			int larger = Array.IndexOf(scales, scales.Max());
			int smaller = Array.IndexOf(scales, scales.Min());

			if (scales[larger] - scales[smaller] < 0.1)
				Assert.Inconclusive("The test needs two monitors of different scales.");

			WindowBounds ownerArea = logical[ownerOnTheLargerScale ? larger : smaller].WorkingArea;
			WindowBounds dialogArea = logical[ownerOnTheLargerScale ? smaller : larger].WorkingArea;

			RunOnWindow(owner =>
			{
				owner.FitToScreens(new WindowBounds(X: ownerArea.X + 100, Y: ownerArea.Y + 100, Width: 500, Height: 400));

				Window dialog = NewWindow();
				dialog.Owner = owner;
				dialog.Show();

				try
				{
					dialog.FitToScreens(new WindowBounds(X: dialogArea.X + 100, Y: dialogArea.Y + 100, Width: 320, Height: 200));

					WindowBounds before = dialog.GetBounds();

					Assert.IsTrue(dialog.TryCenterOverOwner());

					WindowBounds after = dialog.GetBounds();

					Assert.AreEqual(before.Width, after.Width, 1, "The window keeps its logical width on the other monitor.");
					Assert.AreEqual(before.Height, after.Height, 1, "The window keeps its logical height on the other monitor.");

					// The compositor reports both frames in physical pixels.
					WindowBounds dialogFrame = ReadVisibleFrame(dialog.EnsureNativeWindow().Handle);
					WindowBounds ownerFrame = ReadVisibleFrame(owner.EnsureNativeWindow().Handle);

					Assert.AreEqual(ownerFrame.X + (ownerFrame.Width / 2.0), dialogFrame.X + (dialogFrame.Width / 2.0), 4.0);
					Assert.AreEqual(ownerFrame.Y + (ownerFrame.Height / 2.0), dialogFrame.Y + (dialogFrame.Height / 2.0), 4.0);
				}
				finally
				{
					dialog.Close();
				}
			});
		}
		finally
		{
			_ = SetThreadDpiAwarenessContext(previous);
		}
	}

	[TestMethod]
	public void EnterPhysicalPixels_WhereTheWindowSystemHasNoSuchCall_DoesNothing()
	{
		var calls = new List<nint>();

		using (WindowsInterop.PhysicalPixelsScope scope = WindowsInterop.EnterPhysicalPixels(awareness => throw new EntryPointNotFoundException()))
			calls.Add(0);

		Assert.HasCount(1, calls, "Neither entering nor leaving the scope throws.");

		var seen = new List<nint>();

		using (WindowsInterop.EnterPhysicalPixels(awareness =>
		{
			seen.Add(awareness);

			return 7;
		}))
		{
			Assert.HasCount(1, seen);
		}

		CollectionAssert.AreEqual(new nint[] { seen[0], 7 }, seen, "The scope puts back the awareness that the thread had.");
	}

	[TestMethod]
	public void TryCenterOnCursorScreen_KeepsTheWindowInsideTheWorkingAreaUnderTheCursor()
	{
		RunOnWindow(window =>
		{
			WindowBounds? area = WindowExtensions.GetCursorScreenWorkingArea();

			Assert.IsNotNull(area);
			Assert.IsTrue(window.TryCenterOnCursorScreen());

			WindowBounds bounds = window.GetBounds();

			Assert.IsTrue(bounds.X >= area.Value.X && bounds.Y >= area.Value.Y);
			Assert.IsTrue(bounds.X + bounds.Width <= area.Value.X + area.Value.Width);
			Assert.IsTrue(bounds.Y + bounds.Height <= area.Value.Y + area.Value.Height);
		});
	}

	[TestMethod]
	public void Extensions_OfNoWindow_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).CreateTaskbarProgress());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).EnsureNativeWindow());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).FitToScreens(default));
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetVisibleOwner());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetOwnerBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).TryCenterOverOwner());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).TryCenterOnCursorScreen());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).TryCenterOnOwnerScreen());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).SetOwner(default));
	}

	[TestMethod]
	public void AttachCloseGate_CancelsTheFirstCloseAndClosesWindowOnceTheQuestionWasAgreed()
	{
		Window window = NewWindow();
		var answer = new TaskCompletionSource<bool>();
		int questions = 0;

		try
		{
			window.Show();
			WindowCloseGate gate = window.AttachCloseGate(() =>
			{
				questions++;

				return answer.Task;
			});

			bool closed = false;
			window.Closed += (_, _) => closed = true;

			window.Close();

			Assert.IsFalse(closed, "The first close is canceled.");
			Assert.AreEqual(1, questions);
			Assert.IsTrue(gate.IsClosing);

			answer.SetResult(true);
			PumpUntil(() => closed);

			Assert.IsTrue(closed);
			Assert.IsTrue(gate.IsStopped);
		}
		catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			Assert.Inconclusive($"The session has no interactive window station: {exception.Message}");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void AttachCloseGate_WhenTheQuestionIsRefused_KeepsTheWindowOpen()
	{
		Window window = NewWindow();
		bool allowClose = false;

		try
		{
			window.Show();
			WindowCloseGate gate = window.AttachCloseGate(() => Task.FromResult(allowClose));

			bool closed = false;
			window.Closed += (_, _) => closed = true;

			window.Close();
			PumpUntil(() => !gate.IsClosing);

			Assert.IsFalse(closed);
			Assert.IsTrue(window.IsVisible);
		}
		catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			Assert.Inconclusive($"The session has no interactive window station: {exception.Message}");
		}
		finally
		{
			allowClose = true;
			window.Close();
			PumpUntil(() => !window.IsVisible);
		}
	}

	[TestMethod]
	public void AttachCloseGate_WhenAnEarlierHandlerCanceledTheClose_AsksNothing()
	{
		Window window = NewWindow();
		int questions = 0;
		bool keepOpen = true;

		try
		{
			window.Closing += (_, e) => e.Cancel = keepOpen;
			window.Show();

			WindowCloseGate gate = window.AttachCloseGate(() =>
			{
				questions++;

				return Task.FromResult(true);
			});

			window.Close();

			Assert.AreEqual(0, questions);
			Assert.IsFalse(gate.IsClosing);
			Assert.IsTrue(window.IsVisible);
		}
		catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
		{
			Assert.Inconclusive($"The session has no interactive window station: {exception.Message}");
		}
		finally
		{
			keepOpen = false;
			window.Close();
			PumpUntil(() => !window.IsVisible);
		}
	}

	[TestMethod]
	public void AttachCloseGate_OfNoWindowOrNoQuestion_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).AttachCloseGate(() => Task.FromResult(true)));
		Assert.ThrowsExactly<ArgumentNullException>(() => NewWindow().AttachCloseGate(null!));
	}

	[TestMethod]
	public void DecideSessionEnd_WithUnsavedWork_CancelsTheEndOfTheSessionWhileItAsks()
	{
		Window window = NewWindow();
		var answer = new TaskCompletionSource<bool>();
		int questions = 0;
		bool closed = false;

		window.Closed += (_, _) => closed = true;

		WindowCloseGate gate = window.AttachCloseGate(
			() =>
			{
				questions++;

				return answer.Task;
			},
			isDirty: static () => true
		);

		var sessionEnd = new CancelEventArgs();

		WindowCloseGateExtensions.DecideSessionEnd(gate, sessionEnd);

		// WPF would close the window without honoring a canceled close, so the end of the session is what waits for the answer.
		Assert.IsTrue(sessionEnd.Cancel);
		Assert.AreEqual(1, questions);
		Assert.IsTrue(gate.IsClosing);

		answer.SetResult(true);
		PumpUntil(() => closed);

		Assert.IsTrue(closed, "The window closes once the question was agreed.");
	}

	[TestMethod]
	public void DecideSessionEnd_WithNothingUnsaved_LetsTheSessionEndWithoutAQuestion()
	{
		Window window = NewWindow();
		int questions = 0;

		WindowCloseGate gate = window.AttachCloseGate(
			() =>
			{
				questions++;

				return Task.FromResult(true);
			},
			isDirty: static () => false
		);

		var sessionEnd = new CancelEventArgs();

		WindowCloseGateExtensions.DecideSessionEnd(gate, sessionEnd);

		Assert.IsFalse(sessionEnd.Cancel);
		Assert.AreEqual(0, questions);
		Assert.IsFalse(gate.IsStopped, "A session end that skipped the question does not latch the gate.");
		Assert.IsFalse(gate.IsClosing);
	}

	[TestMethod]
	public void DecideSessionEnd_ThatAnotherHandlerCanceled_AsksNothing()
	{
		Window window = NewWindow();
		int questions = 0;

		WindowCloseGate gate = window.AttachCloseGate(() =>
		{
			questions++;

			return Task.FromResult(true);
		});

		var sessionEnd = new CancelEventArgs(cancel: true);

		WindowCloseGateExtensions.DecideSessionEnd(gate, sessionEnd);

		Assert.IsTrue(sessionEnd.Cancel);
		Assert.AreEqual(0, questions);
		Assert.IsFalse(gate.IsClosing);
	}

	[DllImport("user32.dll")]
	private static extern nint SetThreadDpiAwarenessContext(nint context);

	private static WindowBounds ReadVisibleFrame(nint window)
	{
		Assert.AreEqual(0, DwmGetWindowAttribute(window, ExtendedFrameBounds, out NativeRectangle frame, Marshal.SizeOf<NativeRectangle>()));

		return new WindowBounds(X: frame.Left, Y: frame.Top, Width: frame.Right - frame.Left, Height: frame.Bottom - frame.Top);
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint window, int attribute, out NativeRectangle value, int size);

	[StructLayout(LayoutKind.Sequential)]
	private readonly record struct NativeRectangle(int Left, int Top, int Right, int Bottom);

	private static void PumpUntil(Func<bool> done)
	{
		var frame = new System.Windows.Threading.DispatcherFrame();
		var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromMilliseconds(10),
		};

		int ticks = 0;

		timer.Tick += (_, _) =>
		{
			if (done() || ++ticks > 300)
				frame.Continue = false;
		};

		timer.Start();
		System.Windows.Threading.Dispatcher.PushFrame(frame);
		timer.Stop();
	}
}
