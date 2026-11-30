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

	private static readonly KeyNameProfile s_german = KeyNameProfile.ForCulture(new CultureInfo("de-DE"));
	private static readonly KeyNameProfile s_french = KeyNameProfile.ForCulture(new CultureInfo("fr-FR"));
	private static readonly KeyNameProfile s_unlisted = KeyNameProfile.ForCulture(new CultureInfo("ja-JP"));

	private static readonly KeyStroke s_controlShiftDelete = new(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift);

	// The strings are the ones a German layout answers: capitals, and the spelling of its key table.
	private static FakeWindowsKeyboard CreateGermanKeyboard()
	{
		return new FakeWindowsKeyboard(GermanLayout)
			.SetKeyName(GermanLayout, virtualKey: 0x11, scanCode: 0x1D, "STRG", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x10, scanCode: 0x2A, "UMSCHALT", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x12, scanCode: 0x38, "ALT", sideBlind: true)
			.SetKeyName(GermanLayout, virtualKey: 0x20, scanCode: 0x39, "LEER")
			.SetKeyName(GermanLayout, virtualKey: 0x21, scanCode: 0x49, "BILD-NACH-OBEN", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x24, scanCode: 0x47, "POS1", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2D, scanCode: 0x52, "EINFG", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "ENTF", isExtended: true);
	}

	private static KeyNameProfile Read(FakeWindowsKeyboard keyboard) => WindowsKeyNameReader.Read(keyboard.Primitives, keyboard.ThreadId);

	[TestMethod]
	public void Read_AGermanLayout_GivesTheNamesOfItsModifiersAndKeys()
	{
		KeyNameProfile names = Read(CreateGermanKeyboard());

		Assert.AreEqual("STRG", names.ModifierNames[KeyModifiers.Control]);
		Assert.AreEqual("UMSCHALT", names.ModifierNames[KeyModifiers.Shift]);
		Assert.AreEqual("ALT", names.ModifierNames[KeyModifiers.Alt]);
		Assert.AreEqual("LEER", names.KeyNames[KeyCode.Space]);
		Assert.AreEqual("BILD-NACH-OBEN", names.KeyNames[KeyCode.PageUp]);
		Assert.AreEqual("POS1", names.KeyNames[KeyCode.Home]);
		Assert.AreEqual("EINFG", names.KeyNames[KeyCode.Insert]);
		Assert.AreEqual("ENTF", names.KeyNames[KeyCode.Delete]);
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

		Assert.IsEmpty(Read(keyboard).KeyNames);
	}

	[TestMethod]
	public void Read_ALayoutThatNamesNothing_GivesAnEmptyProfile()
	{
		KeyNameProfile names = Read(new FakeWindowsKeyboard(GermanLayout));

		Assert.IsEmpty(names.ModifierNames);
		Assert.IsEmpty(names.KeyNames);
	}

	[TestMethod]
	public void Read_ANameThatTwoKeysShare_GoesToTheFirstKeyOnly()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(GermanLayout)
			.SetKeyName(GermanLayout, virtualKey: 0x2D, scanCode: 0x52, "Del", isExtended: true)
			.SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "Del", isExtended: true);

		KeyNameProfile names = Read(keyboard);

		Assert.AreEqual("Del", names.KeyNames[KeyCode.Insert]);
		Assert.DoesNotContain(KeyCode.Delete, names.KeyNames.Keys);
	}

	[TestMethod]
	public void Read_ABlankName_IsLeftOut()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(GermanLayout).SetKeyName(GermanLayout, virtualKey: 0x2E, scanCode: 0x53, "  ", isExtended: true);

		Assert.IsEmpty(Read(keyboard).KeyNames);
	}

	[TestMethod]
	public void Read_TheNamesOfTheLayout_RenderAndParseThroughTheDesktopFormatter()
	{
		KeyNameProfile names = Read(CreateGermanKeyboard());

		KeyDisplayProfile profile = KeyDisplayProfile.Windows with { Names = names };
		string text = new DesktopKeyDisplayTextFormatter(profile).GetDisplayText(s_controlShiftDelete);

		Assert.AreEqual("STRG+UMSCHALT+ENTF", text, "The names are the layout's own, verbatim.");
		Assert.IsTrue(profile.CreateParser().TryParseStroke(text, out KeyStroke stroke));
		Assert.AreEqual(s_controlShiftDelete, stroke);
		Assert.IsTrue(profile.CreateParser().TryParseStroke("Strg+Umschalt+Entf", out KeyStroke typed), "Matching ignores case.");
		Assert.AreEqual(s_controlShiftDelete, typed);
	}

	[TestMethod]
	public void GetDisplayText_AGermanAFrenchAndAnUnlistedCulture_RenderTheirOwnWords()
	{
		Assert.AreEqual("Strg+Umschalt+Entf", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows with { Names = s_german }).GetDisplayText(s_controlShiftDelete));
		Assert.AreEqual("Ctrl+Maj+Suppr", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows with { Names = s_french }).GetDisplayText(s_controlShiftDelete));
		Assert.AreEqual("Ctrl+Shift+Delete", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows with { Names = s_unlisted }).GetDisplayText(s_controlShiftDelete));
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
