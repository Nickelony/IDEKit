using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>The half of the conversion tests that names the keys and modifier members of this toolkit.</summary>
public sealed partial class KeyCodeConversionTests
{
	private const string ModifierReason = "A modifier key: a stroke carries it as a modifier and never as its primary key.";
	private const string LockReason = "A lock key: it toggles a keyboard state, and the package's key model has no member for it.";

	private const string ProcessingReason =
		"A processing pseudo-key: the toolkit reports it in place of a key that Alt, an IME or a dead key consumed.";

	private const string ImeReason = "A double-byte IME key: it drives an IME conversion state, and the package's key model has no member for it.";
	private const string LegacyReason = "A legacy key that current keyboards do not have, and the package's key model has no member for it.";
	private const string FunctionLayerReason = "An Fn-layer key of a compact keyboard, and the package's key model has no member for it.";

	private const string MediaCenterReason =
		"A media-center or TV-remote key that desktop keyboards do not have, and the package's key model has no member for it.";

	// Every Avalonia key that converts to no key code, with the reason. A key of the toolkit enum that is neither here nor in
	// KeyCodeConversionTable fails ToKeyCode_EveryDefinedKey_IsMappedOrListedAsUnbindable, so a new value forces a decision.
	// The enum has alias members that share a value (Return and Enter, DbeAlphanumeric and OemAttn); one entry covers them all.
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
		(Key.CapsLock, LockReason),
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
		(Key.FnLeftArrow, FunctionLayerReason),
		(Key.FnRightArrow, FunctionLayerReason),
		(Key.FnUpArrow, FunctionLayerReason),
		(Key.FnDownArrow, FunctionLayerReason),
		(Key.MediaHome, MediaCenterReason),
		(Key.MediaChannelList, MediaCenterReason),
		(Key.MediaChannelRaise, MediaCenterReason),
		(Key.MediaChannelLower, MediaCenterReason),
		(Key.MediaPreviousChannel, MediaCenterReason),
		(Key.MediaRecord, MediaCenterReason),
		(Key.MediaRed, MediaCenterReason),
		(Key.MediaGreen, MediaCenterReason),
		(Key.MediaYellow, MediaCenterReason),
		(Key.MediaBlue, MediaCenterReason),
		(Key.MediaMenu, MediaCenterReason),
		(Key.MediaMore, MediaCenterReason),
		(Key.MediaOption, MediaCenterReason),
		(Key.MediaInfo, MediaCenterReason),
		(Key.MediaSearch, MediaCenterReason),
		(Key.MediaSubtitle, MediaCenterReason),
		(Key.MediaTvGuide, MediaCenterReason),
	];

	[TestMethod]
	[DataRow(Key.PrintScreen, KeyCode.PrintScreen)]
	[DataRow(Key.PageDown, KeyCode.PageDown)]
	[DataRow(Key.PageUp, KeyCode.PageUp)]
	[DataRow(Key.OemSemicolon, KeyCode.Semicolon)]
	[DataRow(Key.OemBackslash, KeyCode.IntlBackslash)]
	[DataRow(Key.KanaMode, KeyCode.KanaMode)]
	[DataRow(Key.HanjaMode, KeyCode.HanjaMode)]
	public void ToKeyCode_EngineSpecificKeys_ReturnsExpectedCode(Key key, KeyCode expected) =>
		Assert.AreEqual(expected, KeyCodeConversion.ToKeyCode(key));

	[TestMethod]
	public void ToKeyCode_AvaloniaAliasMembers_ResolveToTheCanonicalCode()
	{
		// Avalonia declares alias members that share a value with the canonical name; the table is keyed
		// by the shared value, so each alias resolves to the same KeyCode.
		Assert.AreEqual(KeyCode.Enter, KeyCodeConversion.ToKeyCode(Key.Return));
		Assert.AreEqual(KeyCode.PrintScreen, KeyCodeConversion.ToKeyCode(Key.Snapshot));
		Assert.AreEqual(KeyCode.PageDown, KeyCodeConversion.ToKeyCode(Key.Next));
		Assert.AreEqual(KeyCode.PageUp, KeyCodeConversion.ToKeyCode(Key.Prior));
		Assert.AreEqual(KeyCode.Semicolon, KeyCodeConversion.ToKeyCode(Key.Oem1));
		Assert.AreEqual(KeyCode.IntlBackslash, KeyCodeConversion.ToKeyCode(Key.Oem102));
		Assert.AreEqual(KeyCode.KanaMode, KeyCodeConversion.ToKeyCode(Key.HangulMode));
		Assert.AreEqual(KeyCode.HanjaMode, KeyCodeConversion.ToKeyCode(Key.KanjiMode));
	}

	[TestMethod]
	public void ToKeyCode_EveryDefinedKeyCode_IsReachableFromSomeAvaloniaKey()
	{
		HashSet<KeyCode> reached = [.. Enum.GetValues<Key>().Select(KeyCodeConversion.ToKeyCode).OfType<KeyCode>()];

		// A gesture is no key, so no Avalonia key converts to it.
		foreach (KeyCode keyCode in Enum.GetValues<KeyCode>().Where(keyCode => !new KeyStroke(keyCode, KeyModifiers.None).IsGesture))
			Assert.Contains(keyCode, reached, $"KeyCode.{keyCode} has no Avalonia key that converts to it.");
	}
}
