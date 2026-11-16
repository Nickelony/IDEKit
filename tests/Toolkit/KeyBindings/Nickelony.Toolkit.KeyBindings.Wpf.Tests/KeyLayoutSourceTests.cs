using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers the source that reads the layout of the UI thread, finds a change by the handle of the layout
/// and raises <c>Changed</c>.
/// </summary>
[STATestClass]
public sealed class KeyLayoutSourceTests
{
	private const nint UsLayout = 0x04090409;
	private const nint AzertyLayout = 0x040C040C;

	private static FakeWindowsKeyboard CreateKeyboard()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(AzertyLayout);

		keyboard
			.SetPlace(handle: AzertyLayout, position: KeyCode.Q, virtualKey: 0x41)
			.SetPlace(handle: AzertyLayout, position: KeyCode.A, virtualKey: 0x51);

		keyboard
			.SetPlace(handle: AzertyLayout, position: KeyCode.W, virtualKey: 0x5A)
			.SetPlace(handle: AzertyLayout, position: KeyCode.Z, virtualKey: 0x57);

		return keyboard;
	}

	private static void RaiseKeyDown(Border scope)
	{
		var args = new KeyEventArgs(keyboard: new FakeKeyboardDevice([Key.A]), inputSource: new FakePresentationSource(), timestamp: 0, key: Key.A)
		{
			RoutedEvent = Keyboard.PreviewKeyDownEvent,
		};

		scope.RaiseEvent(args);
	}

	[TestMethod]
	public void Constructor_ReadsTheActiveLayoutOfTheThread()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();

		using var source = new KeyLayoutSource(new Border(), keyboard.Primitives);

		Assert.AreEqual(KeyCode.Z, source.Current.GetKey(KeyCode.Z));
		Assert.AreEqual(KeyCode.W, source.Current.GetKey(KeyCode.W));
	}

	[TestMethod]
	public void Current_AfterTheHandleChanged_ReadsTheNewLayoutAndRaisesChangedOnce()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();
		using var source = new KeyLayoutSource(new Border(), keyboard.Primitives);

		int raised = 0;
		source.Changed += (_, _) => raised++;

		keyboard.Active = AzertyLayout;

		Assert.AreEqual(KeyCode.W, source.Current.GetKey(KeyCode.Z));
		Assert.AreEqual(KeyCode.Z, source.Current.GetKey(KeyCode.W));
		Assert.AreEqual(1, raised, "The same handle is read once.");
	}

	[TestMethod]
	public void Refresh_TheHandleIsTheSame_ReadsNoLayoutAndRaisesNothing()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();
		using var source = new KeyLayoutSource(new Border(), keyboard.Primitives);

		int raised = 0;
		int reads = keyboard.VirtualKeyReads;

		source.Changed += (_, _) => raised++;

		source.Refresh();
		_ = source.Current;

		Assert.AreEqual(0, raised);
		Assert.AreEqual(reads, keyboard.VirtualKeyReads, "A comparison of the handles reads no virtual key.");
	}

	/// <summary>
	/// A switch within one input language may raise no language event, so a key press of the scope finds it.
	/// </summary>
	[TestMethod]
	public void AKeyPressOfTheScope_AfterASwitchThatRaisedNoEvent_RaisesChanged()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();
		var scope = new Border();

		using var source = new KeyLayoutSource(scope, keyboard.Primitives);

		int raised = 0;
		source.Changed += (_, _) => raised++;

		keyboard.Active = AzertyLayout;
		RaiseKeyDown(scope);

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void AKeyPressThatAnotherHandlerMarkedHandled_StillFindsTheChange()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();
		var scope = new Border();

		scope.PreviewKeyDown += (_, e) => e.Handled = true;

		using var source = new KeyLayoutSource(scope, keyboard.Primitives);

		int raised = 0;
		source.Changed += (_, _) => raised++;

		keyboard.Active = AzertyLayout;
		RaiseKeyDown(scope);

		Assert.AreEqual(1, raised);
	}

	/// <summary>
	/// A validation reads the layout on a pool thread, where the layout of the calling thread would be the wrong one.
	/// </summary>
	[TestMethod]
	public void Current_OnAnotherThread_AnswersTheLayoutOfTheUiThread()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();
		using var source = new KeyLayoutSource(new Border(), keyboard.Primitives);

		keyboard.Active = AzertyLayout;

		KeyLayout? layout = null;

		var thread = new Thread(() => layout = source.Current);

		thread.Start();
		thread.Join();

		Assert.IsNotNull(layout);
		Assert.AreEqual(KeyCode.W, layout.GetKey(KeyCode.Z));
	}

	[TestMethod]
	public void Dispose_StopsTheComparisonAndTheKeyPresses()
	{
		FakeWindowsKeyboard keyboard = CreateKeyboard();

		var scope = new Border();
		var source = new KeyLayoutSource(scope, keyboard.Primitives);

		int raised = 0;
		source.Changed += (_, _) => raised++;

		source.Dispose();
		source.Dispose();

		keyboard.Active = AzertyLayout;
		RaiseKeyDown(scope);
		source.Refresh();

		Assert.AreEqual(0, raised);
		Assert.AreEqual(KeyCode.Z, source.Current.GetKey(KeyCode.Z), "A disposed source answers the layout it had.");
	}

	[TestMethod]
	public void Constructor_NullScope_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new KeyLayoutSource(null!));
}
