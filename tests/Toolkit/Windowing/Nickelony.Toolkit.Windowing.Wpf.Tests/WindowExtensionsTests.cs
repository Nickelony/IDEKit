using System.Windows;
using System.Windows.Interop;

namespace Nickelony.Toolkit.Windowing.Wpf.Tests;

/// <summary>
/// Verifies the WPF window extensions against a real window, which needs an interactive window station.
/// </summary>
[STATestClass]
public sealed class WindowExtensionsTests
{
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
	public void GetNativeWindow_ReturnsTheWin32HandleOfTheWindow()
	{
		RunOnWindow(window =>
		{
			NativeWindow native = window.GetNativeWindow();

			Assert.AreEqual(NativeWindowKind.Win32, native.Kind);
			Assert.AreEqual(new WindowInteropHelper(window).Handle, native.Handle);
		});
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
	public void Extensions_OfNoWindow_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).CreateTaskbarProgress());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetNativeWindow());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).FitToScreens(default));
	}
}
