using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>The half of the conversion tests that names the keys and modifier members of this toolkit.</summary>
public sealed partial class KeyCodeConversionTests
{
	private const string ModifierReason = "A modifier key: a stroke carries it as a modifier and never as its primary key.";
	private const string LockReason = "A lock key: it toggles a keyboard state, and the package's key model has no member for it.";

	private const string ProcessingReason =
		"A processing pseudo-key: the toolkit reports it in place of a key that Alt, an IME or a dead key consumed.";

	private const string ImeReason = "A double-byte IME key: it drives an IME conversion state, and the package's key model has no member for it.";
	private const string LegacyReason = "A legacy key that current keyboards do not have, and the package's key model has no member for it.";

	// Every WPF key that converts to no key code, with the reason. A key of the toolkit enum that is neither here nor in
	// KeyCodeConversionTable fails ToKeyCode_EveryDefinedKey_IsMappedOrListedAsUnbindable, so a new value forces a decision.
	// The enum has alias members that share a value (Capital and CapsLock, DbeAlphanumeric and OemAttn); one entry covers them all.
	private static readonly (Key Key, string Reason)[] s_unbindableKeys =
	[
		(Key.None, "No key: the toolkit reports it when no key is involved."),
		(Key.LeftCtrl, ModifierReason),
		(Key.RightCtrl, ModifierReason),
		(Key.LeftShift, ModifierReason),
		(Key.RightShift, ModifierReason),
		(Key.LeftAlt, ModifierReason),
		(Key.RightAlt, ModifierReason),
		(Key.LWin, ModifierReason),
		(Key.RWin, ModifierReason),
		(Key.Capital, LockReason),
		(Key.NumLock, LockReason),
		(Key.Scroll, LockReason),
		(Key.System, ProcessingReason),
		(Key.ImeProcessed, ProcessingReason),
		(Key.DeadCharProcessed, ProcessingReason),
		(Key.LineFeed, LegacyReason),
		(Key.OemClear, LegacyReason),
		(Key.DbeAlphanumeric, ImeReason),
		(Key.DbeKatakana, ImeReason),
		(Key.DbeHiragana, ImeReason),
		(Key.DbeSbcsChar, ImeReason),
		(Key.DbeDbcsChar, ImeReason),
		(Key.DbeRoman, ImeReason),
		(Key.DbeNoRoman, ImeReason),
		(Key.DbeEnterWordRegisterMode, ImeReason),
		(Key.DbeEnterImeConfigureMode, ImeReason),
		(Key.DbeFlushString, ImeReason),
		(Key.DbeCodeInput, ImeReason),
		(Key.DbeNoCodeInput, ImeReason),
		(Key.DbeDetermineString, ImeReason),
		(Key.DbeEnterDialogConversionMode, ImeReason),
	];

	[TestMethod]
	[DataRow(Key.Snapshot, KeyCode.PrintScreen)]
	[DataRow(Key.Next, KeyCode.PageDown)]
	[DataRow(Key.Prior, KeyCode.PageUp)]
	[DataRow(Key.Oem1, KeyCode.Semicolon)]
	[DataRow(Key.Oem102, KeyCode.IntlBackslash)]
	public void ToKeyCode_EngineSpecificKeys_ReturnsExpectedCode(Key key, KeyCode expected) =>
		Assert.AreEqual(expected, KeyCodeConversion.ToKeyCode(key));

	[TestMethod]
	public void ToWpfKey_EveryDefinedKeyCode_MapsToDefinedWpfKeyAndRoundTrips()
	{
		// A gesture is no key, so it has no WPF key.
		foreach (KeyCode keyCode in Enum.GetValues<KeyCode>().Where(keyCode => !new KeyStroke(keyCode, KeyModifiers.None).IsGesture))
		{
			Key key = KeyCodeConversion.ToWpfKey(keyCode);

			Assert.IsTrue(Enum.IsDefined(key), $"KeyCode.{keyCode} does not map to a defined WPF key.");
			Assert.AreEqual(keyCode, KeyCodeConversion.ToKeyCode(key), $"KeyCode.{keyCode} does not round-trip.");
		}
	}

	[TestMethod]
	public void ToWpfKey_UndefinedKeyCode_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToWpfKey(default));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToWpfKey((KeyCode)153));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToWpfKey(KeyCode.MouseLeft), "A gesture has no WPF key.");
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToWpfKey((KeyCode)200));
	}

	[TestMethod]
	[DataRow(KeyModifiers.None, ModifierKeys.None)]
	[DataRow(KeyModifiers.Control, ModifierKeys.Control)]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta, ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)]
	public void ToWpfModifierKeys_ReturnsWpfFlags(KeyModifiers modifiers, ModifierKeys expected) =>
		Assert.AreEqual(expected, KeyCodeConversion.ToWpfModifierKeys(modifiers));

	[TestMethod]
	public void ToWpfModifierKeys_UndefinedBits_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToWpfModifierKeys((KeyModifiers)16));

	[TestMethod]
	public void ModifierFlags_EveryDefinedCombination_RoundTrips()
	{
		for (int mask = 0; mask < 16; mask++)
		{
			var modifiers = (KeyModifiers)mask;

			Assert.AreEqual(
				modifiers,
				KeyCodeConversion.ToKeyModifiers(KeyCodeConversion.ToWpfModifierKeys(modifiers)),
				$"The 0b{Convert.ToString(mask, 2).PadLeft(4, '0')} combination does not round-trip."
			);
		}
	}
}
