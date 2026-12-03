using Avalonia.Headless;
using Avalonia.Input;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>
/// Verifies that the double tap of Shift reaches the key bindings of the sample window and opens the command palette.
/// </summary>
[TestClass]
public sealed class SampleWindowGestureTests
{
	[TestMethod]
	public async Task TwoQuickTapsOfShift_RunTheCommandPalette()
	{
		using var directory = new TemporaryFolder("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				var ran = new List<string>();

				window.Workbench.Commands.Runner.CommandRunCompleted += (_, e) => ran.Add(e.Request.CommandId);

				Tap(window);
				Tap(window);

				Assert.AreSequenceEqual([SampleCommandIds.CommandPalette], ran);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task AKeyBetweenTheTapsOfShift_RunsNothing()
	{
		using var directory = new TemporaryFolder("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				var ran = new List<string>();

				window.Workbench.Commands.Runner.CommandRunCompleted += (_, e) => ran.Add(e.Request.CommandId);

				Tap(window);
				window.KeyPress(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.A, keySymbol: "a");
				window.KeyRelease(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.A, keySymbol: "a");
				Tap(window);

				Assert.IsEmpty(ran);

				return Task.CompletedTask;
			}
		);
	}

	private static void Tap(SampleWindow window)
	{
		window.KeyPress(key: Key.LeftShift, modifiers: RawInputModifiers.Shift, physicalKey: PhysicalKey.ShiftLeft, keySymbol: null);
		window.KeyRelease(key: Key.LeftShift, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.ShiftLeft, keySymbol: null);
	}
}
