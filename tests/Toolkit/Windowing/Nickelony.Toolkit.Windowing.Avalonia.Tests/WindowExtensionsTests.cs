using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Windowing.Avalonia.Tests;

/// <summary>
/// Verifies the Avalonia window extensions on the headless platform, which lists one screen and gives a window
/// no native handle.
/// </summary>
[TestClass]
public sealed class WindowExtensionsTests
{
	private static Window NewWindow()
	{
		return new()
		{
			Width = 400,
			Height = 300,
			WindowStartupLocation = WindowStartupLocation.Manual,
		};
	}

	[TestMethod]
	public void FitToScreens_OfBoundsOnNoScreen_MovesTheWindowOntoTheScreen()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			WindowFitPlan plan = window.FitToScreens(new WindowBounds(X: -90000, Y: -90000, Width: 400, Height: 300));

			Assert.IsTrue(plan.WasAdjusted);
			Assert.AreEqual(new PixelPoint(plan.Bounds.X, plan.Bounds.Y), window.Position);
			Assert.IsTrue(plan.Bounds.X > -90000 && plan.Bounds.Y > -90000);
			Assert.AreEqual(plan.Bounds.Width / window.DesktopScaling, window.Width, 1.0);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void FitToScreens_OfAWindowLargerThanTheScreen_ShrinksIt()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			WindowFitPlan plan = window.FitToScreens(new WindowBounds(X: 0, Y: 0, Width: 90000, Height: 90000));
			Assert.IsTrue(plan.Bounds.Width < 90000 && plan.Bounds.Height < 90000);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetBounds_OfAWindowMovedAndResizedThenMaximized_ReturnsWhereTheUserLeftIt()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			window.FitToScreens(new WindowBounds(X: 10, Y: 20, Width: 400, Height: 300));

			// The user drags the window and resizes it, and the host reads nothing until it closes.
			window.Position = new PixelPoint(300, 200);
			window.Width = 600;
			window.Height = 500;

			Dispatcher.UIThread.RunJobs();

			window.WindowState = WindowState.Maximized;

			Dispatcher.UIThread.RunJobs();

			WindowBounds bounds = window.GetBounds();

			Assert.AreEqual(300, bounds.X);
			Assert.AreEqual(200, bounds.Y);
			Assert.AreEqual((int)Math.Round(600 * window.DesktopScaling), bounds.Width);
			Assert.AreEqual((int)Math.Round(500 * window.DesktopScaling), bounds.Height);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetBounds_AfterFitToScreens_ReturnsThePositionThatWasSet()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			window.FitToScreens(new WindowBounds(X: 10, Y: 20, Width: 400, Height: 300));

			WindowBounds bounds = window.GetBounds();

			Assert.AreEqual(10, bounds.X);
			Assert.AreEqual(20, bounds.Y);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetBounds_OfAMaximizedWindow_ReturnsTheBoundsItHadInTheNormalState()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			_ = window.FitToScreens(new WindowBounds(X: 10, Y: 20, Width: 400, Height: 300));

			WindowBounds normal = window.GetBounds();

			window.WindowState = WindowState.Maximized;
			window.Position = new PixelPoint(0, 0);
			window.Width = 1280;
			window.Height = 720;

			Assert.AreEqual(normal, window.GetBounds(), "A maximized window returns the bounds it returns to, as a WPF window does.");

			window.WindowState = WindowState.Normal;

			Assert.AreEqual(1280, (int)Math.Round(window.Width * window.DesktopScaling));
			Assert.AreNotEqual(normal, window.GetBounds(), "A window in the normal state reports its frame again.");
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetBounds_OfAWindowThatWasFittedWhileMaximized_ReturnsTheFittedBounds()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			window.WindowState = WindowState.Maximized;

			WindowFitPlan plan = window.FitToScreens(new WindowBounds(X: 30, Y: 40, Width: 500, Height: 350));

			window.Position = new PixelPoint(0, 0);
			window.Width = 1280;
			window.Height = 720;

			Assert.AreEqual(plan.Bounds, window.GetBounds());
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetNativeWindow_OnThePlatformWithoutNativeHandles_ReturnsNoKnownKindAndRequestAttentionIsNotInForce()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			using WindowAttentionHandle request = window.RequestAttention();

			Assert.IsTrue(window.GetNativeWindow()?.Kind is null or NativeWindowKind.Unknown);
			Assert.IsFalse(request.IsInForce);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void CreateTaskbarProgress_OnThePlatformWithoutNativeHandles_IsNotShownAndDoesNotThrow()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			using TaskbarProgressHandle progress = window.CreateTaskbarProgress();

			progress.Set(TaskbarProgressState.Normal, 0.5);
			Assert.IsFalse(progress.IsShown);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void Extensions_OfNoWindow_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).CreateTaskbarProgress());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetNativeWindow());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).FitToScreens(default));
	}

	[TestMethod]
	public void TryCenterOverOwner_CentersTheWindowOnTheBoundsOfTheOwner()
	{
		Window owner = NewWindow();
		owner.Show();
		owner.FitToScreens(new WindowBounds(X: 100, Y: 100, Width: 800, Height: 600));

		Window dialog = NewWindow();
		dialog.Width = 200;
		dialog.Height = 100;
		dialog.Show(owner);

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
			owner.Close();
		}
	}

	[TestMethod]
	public void TryCenterOverOwner_OfAWindowWithoutAnOwner_ReturnsFalse()
	{
		Window window = NewWindow();
		window.Show();

		try
		{
			Assert.IsNull(window.GetOwnerBounds());
			Assert.IsFalse(window.TryCenterOverOwner());
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void GetOwnerBounds_OfANullWindow_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetOwnerBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).TryCenterOverOwner());
	}

	[TestMethod]
	public void AttachCloseGate_OfNoWindowOrNoQuestion_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).AttachCloseGate(() => Task.FromResult(true)));
		Assert.ThrowsExactly<ArgumentNullException>(() => NewWindow().AttachCloseGate(null!));
	}

	[TestMethod]
	public void AttachCloseGate_CancelsTheFirstCloseAndAsksTheQuestion()
	{
		Window window = NewWindow();
		var answer = new TaskCompletionSource<bool>();
		bool allowClose = false;
		int questions = 0;

		window.Show();

		try
		{
			WindowCloseGate gate = window.AttachCloseGate(() =>
			{
				questions++;

				return allowClose ? Task.FromResult(true) : answer.Task;
			});

			bool closed = false;
			window.Closed += (_, _) => closed = true;

			window.Close();

			Assert.IsFalse(closed, "The first close is canceled.");
			Assert.AreEqual(1, questions);
			Assert.IsTrue(gate.IsClosing);

			answer.SetResult(false);
			Dispatcher.UIThread.RunJobs();

			Assert.IsFalse(gate.IsClosing);
			Assert.IsTrue(window.IsVisible);
		}
		finally
		{
			allowClose = true;
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}

	[TestMethod]
	public void AttachCloseGate_WhenAnEarlierHandlerCanceledTheClose_AsksNothing()
	{
		Window window = NewWindow();
		int questions = 0;

		bool keepOpen = true;

		window.Closing += (_, e) => e.Cancel = keepOpen;

		window.Show();

		try
		{
			WindowCloseGate gate = window.AttachCloseGate(() =>
			{
				questions++;

				return Task.FromResult(true);
			});

			window.Close();
			Dispatcher.UIThread.RunJobs();

			Assert.AreEqual(0, questions);
			Assert.IsFalse(gate.IsClosing);
			Assert.IsTrue(window.IsVisible);
		}
		finally
		{
			keepOpen = false;
			window.Close();
			Dispatcher.UIThread.RunJobs();
		}
	}
}
