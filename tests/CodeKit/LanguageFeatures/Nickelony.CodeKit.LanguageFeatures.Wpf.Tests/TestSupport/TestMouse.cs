using System.Runtime.InteropServices;
using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Moves the real cursor over a point of an element and presses and releases the real left button, so a click reaches
/// WPF as the input of a mouse: through the mouse capture and the button state of the mouse device.
/// </summary>
/// <remarks>
/// A test that uses the mouse owns the one pointer of the session, so it does not run alongside another test
/// (<see cref="DoNotParallelizeAttribute"/>), and the scope that <see cref="MoveOver"/> returns puts the cursor back where
/// it was.
/// </remarks>
internal static class TestMouse
{
	private const uint LeftDown = 0x0002;
	private const uint LeftUp = 0x0004;

	/// <summary>Moves the cursor over a point of an element until the element reports the pointer over it.</summary>
	/// <param name="element">The element that lies in a shown window or a popup.</param>
	/// <param name="point">The point in the coordinate space of <paramref name="element"/>.</param>
	/// <param name="isOver">Whether the element the click is meant for reports the pointer over it.</param>
	/// <returns>The scope; dispose it to restore the cursor.</returns>
	/// <remarks>
	/// A session whose window never receives the moved cursor, such as one where another topmost window covers the
	/// point, reports the test inconclusive, so the button is never pressed over another window.
	/// </remarks>
	internal static IDisposable MoveOver(FrameworkElement element, Point point, Func<bool> isOver)
	{
		Point screen = element.PointToScreen(point);

		int x = (int)Math.Round(screen.X);
		int y = (int)Math.Round(screen.Y);

		Assert.IsTrue(GetCursorPos(out Position original), "The test could not read the cursor position.");

		var restoration = new Restoration(original);

		try
		{
			Assert.IsTrue(SetCursorPos(x, y), "The test could not move the cursor.");

			// A person at the desktop can move the cursor away again, so the wait puts it back until the element reports the pointer.
			try
			{
				DispatcherTestHelpers.PumpUntil(
					() =>
					{
						if (isOver())
							return true;

						SetCursorPos(x, y);
						return false;
					},

					TimeSpan.FromSeconds(3.0)
				);
			}
			catch (AssertFailedException)
			{
				Assert.Inconclusive("The window did not receive the moved cursor, so the element reports no pointer over it.");
			}

			return restoration;
		}
		catch
		{
			restoration.Dispose();
			throw;
		}
	}

	/// <summary>Presses the left button where the cursor is.</summary>
	internal static void PressLeft() => mouse_event(flags: LeftDown, dx: 0, dy: 0, data: 0, extraInfo: UIntPtr.Zero);

	/// <summary>Releases the left button where the cursor is.</summary>
	internal static void ReleaseLeft() => mouse_event(flags: LeftUp, dx: 0, dy: 0, data: 0, extraInfo: UIntPtr.Zero);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out Position position);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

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
