namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the key press: a value that carries the character key, the position and the modifiers of one input event,
/// and validates them.
/// </summary>
[TestClass]
public sealed class KeyPressTests
{
	[TestMethod]
	public void Constructor_AKeyAndAPosition_ReadsAsTwoStrokes()
	{
		var press = new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control);

		Assert.AreEqual(KeyCode.Z, press.Key);
		Assert.AreEqual(KeyCode.W, press.Position);
		Assert.AreEqual(KeyModifiers.Control, press.Modifiers);
		Assert.IsTrue(press.IsInitialized);
		Assert.AreEqual(new KeyStroke(KeyCode.Z, KeyModifiers.Control), press.CharacterStroke);
		Assert.AreEqual(new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position), press.PositionStroke);
	}

	/// <summary>
	/// A dead key, a key that an input method processed and a key with no <see cref="KeyCode"/> still have a place
	/// on the keyboard.
	/// </summary>
	[TestMethod]
	public void Constructor_APositionAlone_HasNoCharacterReading()
	{
		var press = new KeyPress(key: null, position: KeyCode.Grave, KeyModifiers.None);

		Assert.IsNull(press.Key);
		Assert.IsNull(press.CharacterStroke);
		Assert.AreEqual(new KeyStroke(KeyCode.Grave, KeyModifiers.None, KeyStrokeKind.Position), press.PositionStroke);
		Assert.IsTrue(press.IsInitialized);
	}

	[TestMethod]
	public void Constructor_AKeyAlone_HasNoPositionReading()
	{
		var press = new KeyPress(KeyCode.F5, position: null, KeyModifiers.None);

		Assert.IsNull(press.Position);
		Assert.IsNull(press.PositionStroke);
		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), press.CharacterStroke);
	}

	[TestMethod]
	public void DefaultValue_IsNotInitializedAndReadsAsNothing()
	{
		KeyPress press = default;

		Assert.IsFalse(press.IsInitialized);
		Assert.IsNull(press.CharacterStroke);
		Assert.IsNull(press.PositionStroke);
		Assert.AreEqual(string.Empty, press.ToString());
	}

	[TestMethod]
	public void Constructor_NeitherAKeyNorAPosition_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress(key: null, position: null, KeyModifiers.Control));

	[TestMethod]
	public void Constructor_AnUndefinedKey_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress((KeyCode)9999, position: null, KeyModifiers.None));

	[TestMethod]
	[DataRow(KeyCode.F5)]
	[DataRow(KeyCode.Enter)]
	[DataRow(KeyCode.Oem8)]
	[DataRow(KeyCode.MouseLeft)]
	public void Constructor_APositionOutsideThePositionSet_Throws(KeyCode position) =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress(KeyCode.A, position, KeyModifiers.None));

	[TestMethod]
	public void Constructor_AGestureKeyWithAPosition_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress(KeyCode.MouseLeft, KeyCode.A, KeyModifiers.None));

	[TestMethod]
	public void Constructor_UndefinedModifierBits_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress(KeyCode.A, KeyCode.A, (KeyModifiers)16));

	[TestMethod]
	public void Constructor_TheDoubleTapOfAModifierWithAModifier_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyPress(KeyCode.ShiftDoubleTap, position: null, KeyModifiers.Control));

	[TestMethod]
	public void ConversionFromAStroke_ByCharacter_HasTheKeyAndNoPosition()
	{
		KeyPress press = new KeyStroke(KeyCode.S, KeyModifiers.Control);

		Assert.AreEqual(KeyCode.S, press.Key);
		Assert.IsNull(press.Position);
		Assert.AreEqual(KeyModifiers.Control, press.Modifiers);
	}

	[TestMethod]
	public void ConversionFromAStroke_ByPosition_HasThePositionAndNoKey()
	{
		KeyPress press = new KeyStroke(KeyCode.S, KeyModifiers.Control, KeyStrokeKind.Position);

		Assert.IsNull(press.Key);
		Assert.AreEqual(KeyCode.S, press.Position);
		Assert.AreEqual(KeyModifiers.Control, press.Modifiers);
	}

	/// <summary>
	/// A gesture is a stroke by character, so the callers that dispatch a mouse gesture or the double tap of a modifier
	/// compile as they are.
	/// </summary>
	[TestMethod]
	public void ConversionFromAStroke_OfAGesture_IsAPressByCharacter()
	{
		KeyPress click = new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Control);
		KeyPress doubleTap = new KeyStroke(KeyCode.ShiftDoubleTap, KeyModifiers.None);

		Assert.AreEqual(KeyCode.MouseLeft, click.Key);
		Assert.IsNull(click.PositionStroke);
		Assert.AreEqual(KeyCode.ShiftDoubleTap, doubleTap.Key);
	}

	[TestMethod]
	public void ConversionFromAStroke_OfTheDefaultStroke_IsTheDefaultPress()
	{
		KeyPress press = default(KeyStroke);

		Assert.IsFalse(press.IsInitialized);
		Assert.AreEqual(default, press);
	}

	[TestMethod]
	public void Equality_ComparesTheKeyThePositionAndTheModifiers()
	{
		var press = new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control);

		Assert.AreEqual(press, new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control));
		Assert.IsTrue(press == new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control));
		Assert.AreEqual(press.GetHashCode(), new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control).GetHashCode());
		Assert.AreNotEqual(press, new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.None));
		Assert.AreNotEqual(press, new KeyPress(KeyCode.Z, position: null, KeyModifiers.Control));
		Assert.IsTrue(press != new KeyPress(KeyCode.A, KeyCode.W, KeyModifiers.Control));
	}

	[TestMethod]
	public void ToString_ShowsEachReading()
	{
		Assert.AreEqual("Control+Z (Control+[W])", new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control).ToString());
		Assert.AreEqual("F5", new KeyPress(KeyCode.F5, position: null, KeyModifiers.None).ToString());
		Assert.AreEqual("[Grave]", new KeyPress(key: null, KeyCode.Grave, KeyModifiers.None).ToString());
	}
}
