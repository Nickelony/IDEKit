using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Moves the real cursor over a point of an element, so the mouse device reports that point to a handler that asks
/// for the pointer position.
/// </summary>
/// <remarks>
/// A synthetic <c>MouseButtonEventArgs</c> carries no position: <c>GetPosition</c> reads the cursor
/// of the desktop. A test that moves the cursor owns the one pointer of the session, so it does not run
/// alongside another test (<see cref="DoNotParallelizeAttribute"/>), and the scope it gets back restores the cursor
/// where it was found.
/// </remarks>
internal static class TestCursor
{
	/// <summary>Moves the cursor over a point of an element and returns the scope that puts the cursor back.</summary>
	/// <param name="element">
	/// The element that lies in a shown window; the window is raised above every other window that is not topmost.
	/// </param>
	/// <param name="point">The point in the coordinate space of <paramref name="element"/>.</param>
	/// <returns>The scope; dispose it to restore the cursor.</returns>
	/// <remarks>
	/// The window receives the mouse input of the new position only when nothing covers the point, and the mouse device
	/// reports the position only after the window received it. A session in which that does not happen within the wait,
	/// such as one in which another topmost window covers the point, reports the test inconclusive.
	/// </remarks>
	internal static IDisposable MoveOver(FrameworkElement element, Point point)
	{
		ArgumentNullException.ThrowIfNull(element);

		Window window = Window.GetWindow(element) ?? throw new InvalidOperationException("The element is not in a window.");
		window.Topmost = true;

		Point screen = element.PointToScreen(point);

		Assert.IsTrue(GetCursorPos(out Position original), "The test could not read the cursor position.");

		var restoration = new Restoration(original);

		try
		{
			int x = (int)Math.Round(screen.X);
			int y = (int)Math.Round(screen.Y);

			Assert.IsTrue(SetCursorPos(x, y), "The test could not move the cursor.");

			// A person at the desktop can move the cursor away again, so the wait puts it back until the mouse device reports the point.
			try
			{
				DispatcherTestHelpers.PumpUntil(
					() =>
					{
						if (IsReportedAt(element, point))
							return true;

						SetCursorPos(x, y);
						return false;
					},

					TimeSpan.FromSeconds(3.0)
				);
			}
			catch (AssertFailedException)
			{
				Assert.Inconclusive("The window did not receive the moved cursor, so the mouse device reports no position over the element.");
			}

			return restoration;
		}
		catch
		{
			restoration.Dispose();
			throw;
		}
	}

	private static bool IsReportedAt(FrameworkElement element, Point point)
	{
		Point reported = Mouse.PrimaryDevice.GetPosition(element);
		return Math.Abs(reported.X - point.X) < 1.0 && Math.Abs(reported.Y - point.Y) < 1.0;
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out Position position);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetCursorPos(int x, int y);

	[StructLayout(LayoutKind.Sequential)]
	private readonly struct Position
	{
		public readonly int X;
		public readonly int Y;
	}

	private sealed class Restoration(Position original) : IDisposable
	{
		public void Dispose() => SetCursorPos(original.X, original.Y);
	}
}
