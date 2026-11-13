using Avalonia;
using Avalonia.Controls;

namespace Nickelony.Toolkit.Windowing.Avalonia.Tests;

/// <summary>Verifies the Avalonia window extensions on the headless platform, which lists one screen and gives a window no native handle.</summary>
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
	public void Extensions_OfNoWindow_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetNativeWindow());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).GetBounds());
		Assert.ThrowsExactly<ArgumentNullException>(() => ((Window)null!).FitToScreens(default));
	}
}
