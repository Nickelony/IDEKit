using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>
/// Covers the source of the layout: the read of the layout of Windows through the calls of the keyboard, and the layout
/// that a source learns on a platform that offers no call to list one.
/// </summary>
[TestClass]
public sealed class KeyLayoutSourceTests
{
	private const nint UsLayout = 0x04090409;
	private const nint AzertyLayout = 0x040C040C;

	private static FakeWindowsKeyboard CreateKeyboard()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(AzertyLayout);

		keyboard
			.SetPlace(handle: AzertyLayout, position: KeyCode.W, virtualKey: 0x5A)
			.SetPlace(handle: AzertyLayout, position: KeyCode.Z, virtualKey: 0x57);

		return keyboard;
	}

	private static Window CreateWindow()
	{
		var window = new Window { Content = new TextBox() };

		window.Show();

		return window;
	}

	[TestMethod]
	public void OnWindows_TheSourceReadsTheActiveLayoutOfTheThread()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			FakeWindowsKeyboard keyboard = CreateKeyboard();
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, keyboard.Primitives);

			Assert.AreEqual(KeyCode.W, source.Current.GetKey(KeyCode.W));
			Assert.AreEqual(";", source.Current.GetLabel(KeyCode.Semicolon));

			window.Close();
		});
	}

	[TestMethod]
	public void OnWindows_AfterTheHandleChanged_TheSourceReadsTheNewLayoutAndRaisesChangedOnce()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			FakeWindowsKeyboard keyboard = CreateKeyboard();
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, keyboard.Primitives);

			int raised = 0;
			source.Changed += (_, _) => raised++;

			keyboard.Active = AzertyLayout;

			Assert.AreEqual(KeyCode.Z, source.Current.GetKey(KeyCode.W));
			Assert.AreEqual(KeyCode.W, source.Current.GetKey(KeyCode.Z));
			Assert.AreEqual(1, raised);

			window.Close();
		});
	}

	/// <summary>
	/// Avalonia has no language event, so a key press of the scope is where the source compares the handle.
	/// </summary>
	[TestMethod]
	public void OnWindows_AKeyPressOfTheScope_FindsTheSwitch()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			FakeWindowsKeyboard keyboard = CreateKeyboard();
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, keyboard.Primitives);

			int raised = 0;
			source.Changed += (_, _) => raised++;

			keyboard.Active = AzertyLayout;
			window.KeyPress(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.A, keySymbol: "a");

			Assert.AreEqual(1, raised);

			window.Close();
		});
	}

	[TestMethod]
	public void Dispose_StopsObservingTheKeyPressesOfTheScope()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			FakeWindowsKeyboard keyboard = CreateKeyboard();
			Window window = CreateWindow();

			var source = new KeyLayoutSource(window, keyboard.Primitives);

			int raised = 0;
			source.Changed += (_, _) => raised++;

			source.Dispose();
			source.Dispose();

			keyboard.Active = AzertyLayout;
			window.KeyPress(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.A, keySymbol: "a");

			Assert.AreEqual(0, raised);

			window.Close();
		});
	}

	/// <summary>
	/// A place that no press has shown answers <see langword="null"/>, never the US key, so the conflict check treats
	/// it as positional.
	/// </summary>
	[TestMethod]
	public void WhereTheSourceLearns_AFreshSourceKnowsNoPlace()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			Assert.IsNull(source.Current.GetKey(KeyCode.W));
			Assert.IsNull(source.Current.GetLabel(KeyCode.Slash));

			window.Close();
		});
	}

	[TestMethod]
	public void WhereTheSourceLearns_AnUnmodifiedPressRecordsThePairOfPlaceAndKey()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			int raised = 0;
			source.Changed += (_, _) => raised++;

			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.W, keySymbol: "z");

			Assert.AreEqual(KeyCode.Z, source.Current.GetKey(KeyCode.W));
			Assert.IsNull(source.Current.GetKey(KeyCode.Z), "The place Z was not pressed.");
			Assert.AreEqual(0, raised, "A press that adds a pair raises no event, so a press does not rebuild the menus.");

			window.Close();
		});
	}

	[TestMethod]
	public void WhereTheSourceLearns_APressWithAModifier_RecordsNothing()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.Control, physicalKey: PhysicalKey.W, keySymbol: null);
			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.Shift, physicalKey: PhysicalKey.W, keySymbol: "Z");

			Assert.IsNull(source.Current.GetKey(KeyCode.W));

			window.Close();
		});
	}

	[TestMethod]
	public void WhereTheSourceLearns_ThePunctuationKeyOfAnUnmodifiedPressGetsTheLabelOfItsSymbol()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			window.KeyPress(key: Key.OemQuestion, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Backslash, keySymbol: "#");
			window.KeyPress(key: Key.A, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.A, keySymbol: "a");

			Assert.AreEqual(KeyCode.Slash, source.Current.GetKey(KeyCode.Backslash));
			Assert.AreEqual("#", source.Current.GetLabel(KeyCode.Slash));
			Assert.IsNull(source.Current.GetLabel(KeyCode.A), "A letter shows its key name under every layout, so it takes no label.");

			window.Close();
		});
	}

	/// <summary>
	/// A pair that contradicts a stored pair means the layout changed, so the source drops every stored pair and keeps
	/// the new one.
	/// </summary>
	[TestMethod]
	public void WhereTheSourceLearns_APairThatContradictsAStoredPair_DropsTheStoredPairsAndRaisesChanged()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.W, keySymbol: "z");
			window.KeyPress(key: Key.Q, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Q, keySymbol: "q");

			int raised = 0;
			source.Changed += (_, _) => raised++;

			// The layout changed: the place W now holds the key W.
			window.KeyPress(key: Key.W, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.W, keySymbol: "w");

			Assert.AreEqual(1, raised);
			Assert.AreEqual(KeyCode.W, source.Current.GetKey(KeyCode.W));
			Assert.IsNull(source.Current.GetKey(KeyCode.Q), "The pairs of the old layout are gone.");

			window.Close();
		});
	}

	[TestMethod]
	public void WhereTheSourceLearns_APressOfAPairThatItAlreadyHolds_RaisesNothing()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();

			using var source = new KeyLayoutSource(window, primitives: null);

			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.W, keySymbol: "z");

			int raised = 0;
			source.Changed += (_, _) => raised++;

			window.KeyPress(key: Key.Z, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.W, keySymbol: "z");

			Assert.AreEqual(0, raised);

			window.Close();
		});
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
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();
			using var source = new KeyLayoutSource(window, CreateNamedKeyboard().Primitives);

			KeyNameProfile names = source.ReadKeyNames();

			Assert.AreEqual("STRG", names.ModifierNames[KeyModifiers.Control]);
			Assert.AreEqual("ENTF", names.KeyNames[KeyCode.Delete]);

			window.Close();
		});
	}

	[TestMethod]
	public void ReadKeyNames_OnAnotherThread_Throws()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();
			FakeWindowsKeyboard keyboard = CreateNamedKeyboard();
			uint caller = keyboard.ThreadId;

			using var source = new KeyLayoutSource(window, keyboard.Primitives with { GetCurrentThreadId = () => caller });

			caller = keyboard.ThreadId + 1;

			Assert.ThrowsExactly<InvalidOperationException>(() => source.ReadKeyNames());

			window.Close();
		});
	}

	/// <summary>A source that learns its layout from presses reads no layout of the operating system, so it has no names.</summary>
	[TestMethod]
	public void ReadKeyNames_ASourceThatReadsNoLayoutOfTheSystem_GivesNoNames()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();
			using var source = new KeyLayoutSource(window, primitives: null);

			Assert.AreSame(KeyNameProfile.Neutral, source.ReadKeyNames());
			Assert.AreSame(KeyNameProfile.Neutral, Task.Run(source.ReadKeyNames).GetAwaiter().GetResult(), "It reads no layout, so no thread is wrong.");

			window.Close();
		});
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void ReadKeyNames_OnWindows_NamesTheModifiersAndKeysOfTheActiveLayout()
	{
		AvaloniaToolkitTestHost.Run(() =>
		{
			Window window = CreateWindow();
			using var source = new KeyLayoutSource(window);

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

			window.Close();
		});
	}
}
