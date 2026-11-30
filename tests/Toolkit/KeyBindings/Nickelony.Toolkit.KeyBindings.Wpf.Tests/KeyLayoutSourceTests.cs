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

	private static FakeWindowsKeyboard CreateNamedKeyboard() =>
		new FakeWindowsKeyboard(UsLayout)
			.SetKeyName(UsLayout, virtualKey: 0x11, scanCode: 0x1D, "STRG", sideBlind: true)
			.SetKeyName(UsLayout, virtualKey: 0x2E, scanCode: 0x53, "ENTF", isExtended: true);

	[TestMethod]
	public void ReadKeyNames_OnTheThreadOfTheSource_GivesTheNamesOfItsLayoutVerbatim()
	{
		using var source = new KeyLayoutSource(new Border(), CreateNamedKeyboard().Primitives);

		KeyNameProfile names = source.ReadKeyNames();

		Assert.AreEqual("STRG", names.ModifierNames[KeyModifiers.Control]);
		Assert.AreEqual("ENTF", names.KeyNames[KeyCode.Delete]);
	}

	/// <summary>Windows names a key for the layout of the calling thread, so another thread would read the wrong layout.</summary>
	[TestMethod]
	public void ReadKeyNames_OnAnotherThread_Throws()
	{
		FakeWindowsKeyboard keyboard = CreateNamedKeyboard();
		uint caller = keyboard.ThreadId;

		using var source = new KeyLayoutSource(new Border(), keyboard.Primitives with { GetCurrentThreadId = () => caller });

		caller = keyboard.ThreadId + 1;

		Assert.ThrowsExactly<InvalidOperationException>(() => source.ReadKeyNames());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void ReadKeyNames_OnWindows_NamesTheModifiersAndKeysOfTheActiveLayout()
	{
		using var source = new KeyLayoutSource(new Border());

		KeyNameProfile names = source.ReadKeyNames();

		foreach (KeyModifiers modifier in new[] { KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt })
			Assert.IsFalse(string.IsNullOrWhiteSpace(names.ModifierNames.GetValueOrDefault(modifier)), $"The layout names {modifier}.");

		foreach (KeyCode key in new[] { KeyCode.Delete, KeyCode.Enter, KeyCode.Space, KeyCode.Backspace, KeyCode.PageUp })
			Assert.IsFalse(string.IsNullOrWhiteSpace(names.KeyNames.GetValueOrDefault(key)), $"The layout names {key}.");

		var stroke = new KeyStroke(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift);
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with { Names = names };
		string text = new DesktopKeyDisplayTextFormatter(profile).GetDisplayText(stroke);

		Assert.AreEqual($"{names.ModifierNames[KeyModifiers.Control]}+{names.ModifierNames[KeyModifiers.Shift]}+{names.KeyNames[KeyCode.Delete]}", text);
		Assert.IsTrue(profile.CreateParser().TryParseStroke(text, out KeyStroke readBack), text);
		Assert.AreEqual(stroke, readBack);
	}
}
