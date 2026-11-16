using System.Reflection;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>Drives the activation of a headless test window.</summary>
internal static class TestWindows
{
	/// <summary>
	/// Raises the deactivation that the platform reports when the user switches to another window.
	/// The headless platform moves the focus on an activation instead, so the platform callback is invoked directly
	/// and leaves the focus where it is.
	/// </summary>
	internal static void Deactivate(Window window)
	{
		PropertyInfo callback = typeof(IWindowBaseImpl).GetProperty(
			"Deactivated",
			BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
		)!;

		((Action)callback.GetValue(window.PlatformImpl)!).Invoke();
	}
}
