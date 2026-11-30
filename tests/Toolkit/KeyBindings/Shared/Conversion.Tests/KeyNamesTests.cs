using System.Globalization;
using Nickelony.Toolkit.KeyBindings.Testing;

#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

#endif

/// <summary>
/// Pins the names of the modifiers and the named keys in an adapter: the words of a culture through the neutral
/// formatter and parser, and the words of the keyboard layout through the Windows read that the adapters share.
/// </summary>
/// <remarks>
/// <c>[TestClass]</c> is deliberate: the suite reads tables and touches no event pipeline of the toolkit.
/// </remarks>
[TestClass]
public sealed class KeyNamesTests
{
	private const nint GermanLayout = 0x04070407;

	private static readonly CultureInfo s_german = new("de-DE");
	private static readonly CultureInfo s_french = new("fr-FR");
	private static readonly CultureInfo s_unlisted = new("ja-JP");

	private static readonly KeyStroke s_controlShiftDelete = new(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift);

	private static FakeWindowsKeyboard CreateGermanKeyboard()
	{
		return new FakeWindowsKeyboard(GermanLayout)
			.SetKeyName(GermanLayout, virtualKey: 0x11, scanCode: 0x1D, "Strg", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x10, scanCode: 0x2A, "Umschalt", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x12, scanCode: 0x38, "Alt", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x20, scanCode: 0x39, "Leertaste")
			.SetKeyName(GermanLayout, virtualKey: 0x21, scanCode: 0x49, "Bild auf", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x24, scanCode: 0x47, "Pos1", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2D, scanCode: 0x52, "Einfg", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "Entf", isExtended: true);
	}

	[TestMethod]
	public void Read_AGermanLayout_GivesTheNamesOfItsModifiersAndKeys()
	{
		KeyNameProfile names = WindowsKeyNameReader.Read(CreateGermanKeyboard().Primitives);

		Assert.AreEqual("Strg", names.ModifierNames[KeyModifiers.Control]);
		Assert.AreEqual("Umschalt", names.ModifierNames[KeyModifiers.Shift]);
		Assert.AreEqual("Alt", names.ModifierNames[KeyModifiers.Alt]);
		Assert.AreEqual("Leertaste", names.KeyNames[KeyCode.Space]);
		Assert.AreEqual("Bild auf", names.KeyNames[KeyCode.PageUp]);
		Assert.AreEqual("Pos1", names.KeyNames[KeyCode.Home]);
		Assert.AreEqual("Einfg", names.KeyNames[KeyCode.Insert]);
		Assert.AreEqual("Entf", names.KeyNames[KeyCode.Delete]);
		Assert.DoesNotContain(KeyCode.Left, names.KeyNames.Keys, "A key the layout gives no name is left to the display profile.");
	}

	/// <summary>
	/// A navigation key reports the scan code of its keypad twin, so the layout names it only for the flags that mark it
	/// extended; the name of the keypad key must not reach it.
	/// </summary>
	[TestMethod]
	public void Read_ANavigationKey_AsksForTheExtendedKeyAndNotForItsKeypadTwin()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(GermanLayout).SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "Num ,");

		Assert.IsEmpty(WindowsKeyNameReader.Read(keyboard.Primitives).KeyNames);
	}

	[TestMethod]
	public void Read_ALayoutThatNamesNothing_GivesAnEmptyProfile()
	{
		KeyNameProfile names = WindowsKeyNameReader.Read(new FakeWindowsKeyboard(GermanLayout).Primitives);

		Assert.IsEmpty(names.ModifierNames);
		Assert.IsEmpty(names.KeyNames);
	}

	[TestMethod]
	public void Read_ANameThatTwoKeysShare_GoesToTheFirstKeyOnly()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(GermanLayout)
			.SetKeyName(GermanLayout, virtualKey: 0x2D, scanCode: 0x52, "Del", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "Del", isExtended: true);

		KeyNameProfile names = WindowsKeyNameReader.Read(keyboard.Primitives);

		Assert.AreEqual("Del", names.KeyNames[KeyCode.Insert]);
		Assert.DoesNotContain(KeyCode.Delete, names.KeyNames.Keys);
	}

	[TestMethod]
	public void Read_ABlankName_IsLeftOut()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(GermanLayout).SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "  ", isExtended: true);

		Assert.IsEmpty(WindowsKeyNameReader.Read(keyboard.Primitives).KeyNames);
	}

	[TestMethod]
	public void Read_TheNamesOfTheLayout_RenderAndParseThroughTheDesktopFormatter()
	{
		KeyNameProfile names = WindowsKeyNameReader.Read(CreateGermanKeyboard().Primitives);

		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, names);
		string text = formatter.GetDisplayText(s_controlShiftDelete);

		Assert.AreEqual("Strg+Umschalt+Entf", text);
		Assert.IsTrue(KeyDisplayProfile.Windows.CreateParser(names).TryParseStroke(text, out KeyStroke stroke));
		Assert.AreEqual(s_controlShiftDelete, stroke);
	}

	/// <summary>
	/// Windows answers the names of the keyboard layout of the calling thread, whichever language the interface has.
	/// </summary>
	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void ReadKeyNames_OnWindows_NamesTheModifiersAndKeysOfTheActiveLayout()
	{
		KeyNameProfile names = KeyLayoutSource.ReadKeyNames();

		foreach (KeyModifiers modifier in new[] { KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt })
			Assert.IsFalse(string.IsNullOrWhiteSpace(names.ModifierNames.GetValueOrDefault(modifier)), $"The layout names {modifier}.");

		foreach (KeyCode key in new[] { KeyCode.Delete, KeyCode.Enter, KeyCode.Space, KeyCode.Backspace, KeyCode.PageUp })
			Assert.IsFalse(string.IsNullOrWhiteSpace(names.KeyNames.GetValueOrDefault(key)), $"The layout names {key}.");

		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, names);
		string text = formatter.GetDisplayText(s_controlShiftDelete);

		Assert.AreEqual($"{names.ModifierNames[KeyModifiers.Control]}+{names.ModifierNames[KeyModifiers.Shift]}+{names.KeyNames[KeyCode.Delete]}", text);
		Assert.IsTrue(KeyDisplayProfile.Windows.CreateParser(names).TryParseStroke(text, out KeyStroke stroke), text);
		Assert.AreEqual(s_controlShiftDelete, stroke);
	}

	[TestMethod]
	[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
	public void ReadKeyNames_OffWindows_NamesNothingSoTheProfileSpellsEveryWord()
	{
		KeyNameProfile names = KeyLayoutSource.ReadKeyNames();

		Assert.IsEmpty(names.ModifierNames);
		Assert.IsEmpty(names.KeyNames);
		Assert.AreEqual(
			"Ctrl+Shift+Delete",
			new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, names).GetDisplayText(s_controlShiftDelete)
		);
	}

	[TestMethod]
	public void GetDisplayText_AGermanAFrenchAndAnUnlistedCulture_RenderTheirOwnWords()
	{
		Assert.AreEqual("Strg+Umschalt+Entf", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german).GetDisplayText(s_controlShiftDelete));
		Assert.AreEqual("Ctrl+Maj+Suppr", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_french).GetDisplayText(s_controlShiftDelete));
		Assert.AreEqual("Ctrl+Shift+Delete", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_unlisted).GetDisplayText(s_controlShiftDelete));
	}

	[TestMethod]
	public void TryParse_AGermanAFrenchAndAnUnlistedCulture_ReadTheirOwnWordsAndTheCanonicalOnes()
	{
		Assert.IsTrue(KeyStroke.TryParse("Strg+Umschalt+Entf", s_german, out KeyStroke german));
		Assert.IsTrue(KeyStroke.TryParse("Ctrl+Maj+Suppr", s_french, out KeyStroke french));
		Assert.IsTrue(KeyStroke.TryParse("Ctrl+Shift+Delete", s_unlisted, out KeyStroke unlisted));

		Assert.AreEqual(s_controlShiftDelete, german);
		Assert.AreEqual(s_controlShiftDelete, french);
		Assert.AreEqual(s_controlShiftDelete, unlisted);

		Assert.IsFalse(KeyStroke.TryParse("Strg+Umschalt+Entf", s_unlisted, out _));
	}
}
