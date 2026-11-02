using Avalonia.Input;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

[TestClass]
public sealed class KeyEventArgsExtensionsTests
{
	[TestMethod]
	public void ToKeyStroke_Modifiers_ReturnsStroke()
	{
		var stroke = TestKeyEvents.CreateKeyDown(Key.S, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Shift).ToKeyStroke();

		Assert.IsNotNull(stroke);
		Assert.AreEqual(KeyCode.S, stroke.Value.Key);
		Assert.AreEqual(KeyModifiers.Control | KeyModifiers.Shift, stroke.Value.Modifiers);
	}

	[TestMethod]
	public void ToKeyStroke_AllModifiers_AreRecognized()
	{
		var stroke = TestKeyEvents
			.CreateKeyDown(Key.F9, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Shift | AvaloniaKeyModifiers.Alt | AvaloniaKeyModifiers.Meta)
			.ToKeyStroke();

		Assert.IsNotNull(stroke);
		Assert.AreEqual(KeyCode.F9, stroke.Value.Key);
		Assert.AreEqual(KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta, stroke.Value.Modifiers);
	}

	[TestMethod]
	public void ToKeyStroke_WithoutModifiers_ReturnsStroke()
	{
		var stroke = TestKeyEvents.CreateKeyDown(Key.F9).ToKeyStroke();

		Assert.IsNotNull(stroke);
		Assert.AreEqual(KeyCode.F9, stroke.Value.Key);
		Assert.AreEqual(KeyModifiers.None, stroke.Value.Modifiers);
	}

	[TestMethod]
	[DataRow(Key.None)]
	[DataRow(Key.LeftCtrl)]
	[DataRow(Key.System)]
	[DataRow(Key.ImeProcessed)]
	[DataRow(Key.DeadCharProcessed)]
	[DataRow(Key.LineFeed)]
	public void ToKeyStroke_UnbindableKeys_ReturnNull(Key key) => Assert.IsNull(TestKeyEvents.CreateKeyDown(key).ToKeyStroke());

	[TestMethod]
	public void ToKeyStroke_NullEvent_Throws()
	{
		KeyEventArgs? args = null;
		Assert.ThrowsExactly<ArgumentNullException>(() => args!.ToKeyStroke());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(Key.E, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "ę")]
	[DataRow(Key.E, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt | AvaloniaKeyModifiers.Shift, "Ę")]
	[DataRow(Key.E, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "é")]
	[DataRow(Key.D4, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "€")]
	[DataRow(Key.OemQuotes, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "´")]
	public void IsAltGr_ControlAndAltWithAPrintableSymbol_ReturnsTrue(Key key, AvaloniaKeyModifiers modifiers, string keySymbol)
	{
		// Windows reports AltGr as Control and Alt, and the layout supplies the symbol: the examples are the keys of the Polish programmer and
		// United Kingdom layouts, and a dead key.
		Assert.IsTrue(TestKeyEvents.CreateKeyDown(key, modifiers, keySymbol).IsAltGr());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(null)]
	[DataRow("")]
	[DataRow(" ")]
	[DataRow("\b")]
	[DataRow("\t")]
	[DataRow("\r")]
	[DataRow("\u001b")]
	[DataRow("\u0005")]
	public void IsAltGr_ControlAndAltWithoutAPrintableSymbol_ReturnsFalse(string? keySymbol)
	{
		// A Ctrl+Alt chord on an F-key, or on a key the layout types nothing for, carries no symbol, and a whitespace or control symbol, such as
		// Avalonia reports for Space, Backspace, Tab, Enter and Escape, does not count either.
		Assert.IsFalse(TestKeyEvents.CreateKeyDown(Key.F, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, keySymbol).IsAltGr());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(AvaloniaKeyModifiers.None)]
	[DataRow(AvaloniaKeyModifiers.Control)]
	[DataRow(AvaloniaKeyModifiers.Alt)]
	[DataRow(AvaloniaKeyModifiers.Alt | AvaloniaKeyModifiers.Shift)]
	[DataRow(AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Shift)]
	public void IsAltGr_AModifierPairOtherThanControlAndAlt_ReturnsFalse(AvaloniaKeyModifiers modifiers)
	{
		// Alt alone reports the base character of the key, as Windows does for a system key, so a symbol without Control is no AltGr.
		Assert.IsFalse(TestKeyEvents.CreateKeyDown(Key.E, modifiers, "E").IsAltGr());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void IsAltGr_OnLinuxAndMacOS_ReturnsFalse()
	{
		// X11 and Wayland never report AltGr as Control and Alt, and a macOS symbol ignores the Control key, so the pair marks a genuine chord.
		Assert.IsFalse(TestKeyEvents.CreateKeyDown(Key.E, AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt, "e").IsAltGr());
	}

	[TestMethod]
	public void IsAltGr_NullEvent_Throws()
	{
		KeyEventArgs? args = null;
		Assert.ThrowsExactly<ArgumentNullException>(() => args!.IsAltGr());
	}
}
