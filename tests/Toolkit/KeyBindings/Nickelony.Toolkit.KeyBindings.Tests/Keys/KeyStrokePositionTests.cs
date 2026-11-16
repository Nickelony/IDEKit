using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the kind of a stroke: a stroke by position names a key of the position set, and its text wraps the key
/// in brackets.
/// </summary>
[TestClass]
public sealed class KeyStrokePositionTests
{
	private static IEnumerable<KeyCode> Places => Enum.GetValues<KeyCode>().Where(TestKeyLayouts.IsPlace);

	[TestMethod]
	public void Kind_OfAStrokeBuiltWithoutAKind_IsCharacter()
	{
		Assert.AreEqual(KeyStrokeKind.Character, new KeyStroke(KeyCode.W, KeyModifiers.Control).Kind);
		Assert.AreEqual(KeyStrokeKind.Character, default(KeyStroke).Kind);
	}

	[TestMethod]
	public void Constructor_AKeyOfThePositionSet_StoresThePositionKind()
	{
		var stroke = new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position);

		Assert.AreEqual(KeyCode.W, stroke.Key);
		Assert.AreEqual(KeyModifiers.Control, stroke.Modifiers);
		Assert.AreEqual(KeyStrokeKind.Position, stroke.Kind);
		Assert.IsTrue(stroke.IsInitialized);
	}

	[TestMethod]
	public void Constructor_EveryKeyOfThePositionSet_IsAccepted()
	{
		Assert.HasCount(26 + 10 + 12, Places);

		foreach (KeyCode place in Places)
			Assert.AreEqual(KeyStrokeKind.Position, new KeyStroke(place, KeyModifiers.None, KeyStrokeKind.Position).Kind, place.ToString());
	}

	/// <summary>
	/// A function key, an arrow, Enter, a keypad key, a media key and a gesture are the same key on every layout,
	/// and the keys that sit at no place of the US block have no position either, so a position would be a second
	/// spelling of one binding.
	/// </summary>
	[TestMethod]
	[DataRow(KeyCode.F5)]
	[DataRow(KeyCode.Enter)]
	[DataRow(KeyCode.Left)]
	[DataRow(KeyCode.Space)]
	[DataRow(KeyCode.NumPad1)]
	[DataRow(KeyCode.Add)]
	[DataRow(KeyCode.VolumeUp)]
	[DataRow(KeyCode.Oem8)]
	[DataRow(KeyCode.AbntC1)]
	[DataRow(KeyCode.AbntC2)]
	[DataRow(KeyCode.MouseLeft)]
	[DataRow(KeyCode.ShiftDoubleTap)]
	public void Constructor_AKeyOutsideThePositionSet_Throws(KeyCode key) =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyStroke(key, KeyModifiers.None, KeyStrokeKind.Position));

	[TestMethod]
	public void Constructor_AnUndefinedKind_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyStroke(KeyCode.W, KeyModifiers.None, (KeyStrokeKind)7));

	[TestMethod]
	public void Equality_ComparesTheKind_SoTheTwoSpellingsOfOneLetterAreTwoStrokes()
	{
		var byCharacter = new KeyStroke(KeyCode.W, KeyModifiers.Control);
		var byPosition = new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position);

		Assert.AreNotEqual(byCharacter, byPosition);
		Assert.AreEqual(byPosition, new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position));
		Assert.AreNotEqual(new KeyChord(byCharacter), new KeyChord(byPosition));
	}

	[TestMethod]
	[DataRow(KeyCode.W, KeyModifiers.Control, "Control+[W]")]
	[DataRow(KeyCode.D1, KeyModifiers.None, "[1]")]
	[DataRow(KeyCode.LeftBracket, KeyModifiers.Alt, "Alt+[LeftBracket]")]
	[DataRow(KeyCode.IntlBackslash, KeyModifiers.Control | KeyModifiers.Shift, "Control+Shift+[IntlBackslash]")]
	public void ToString_OfAStrokeByPosition_WrapsTheKeyInBrackets(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, new KeyStroke(key, modifiers, KeyStrokeKind.Position).ToString());

	[TestMethod]
	public void ToString_OfAStrokeByCharacter_HasNoBrackets() =>
		Assert.AreEqual("Control+W", new KeyStroke(KeyCode.W, KeyModifiers.Control).ToString());

	[TestMethod]
	public void TryParse_TheTextOfEveryStrokeByPosition_ReadsBackTheSameStroke()
	{
		foreach (KeyCode place in Places)
		{
			var stroke = new KeyStroke(place, KeyModifiers.Control | KeyModifiers.Alt, KeyStrokeKind.Position);

			Assert.IsTrue(KeyStroke.TryParse(stroke.ToString(), out KeyStroke parsed), stroke.ToString());
			Assert.AreEqual(stroke, parsed);
		}
	}

	[TestMethod]
	[DataRow("[1]", KeyCode.D1)]
	[DataRow("[D1]", KeyCode.D1)]
	[DataRow("[d1]", KeyCode.D1)]
	[DataRow("[w]", KeyCode.W)]
	[DataRow("[Comma]", KeyCode.Comma)]
	[DataRow("[leftbracket]", KeyCode.LeftBracket)]
	public void TryParse_AnyCaseAndTheNumeralOrTheMemberNameOfADigit_IsOneKey(string text, KeyCode expected)
	{
		Assert.IsTrue(KeyStroke.TryParse(text, out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(expected, KeyModifiers.None, KeyStrokeKind.Position), stroke);
	}

	/// <summary>
	/// The bracketed reading applies only to a whole canonical name, so a label, an alias, a key without a position
	/// and a symbol are no stroke.
	/// </summary>
	[TestMethod]
	[DataRow("[,]")]
	[DataRow("Ctrl+[,]")]
	[DataRow("[F5]")]
	[DataRow("[Enter]")]
	[DataRow("[Oem8]")]
	[DataRow("[Esc]")]
	[DataRow("[]")]
	[DataRow("[W")]
	[DataRow("W]")]
	[DataRow("[ W ]")]
	[DataRow("[[W]]")]
	public void TryParse_ABracketedTextThatIsNoCanonicalNameOfAPlace_IsNoStroke(string text)
	{
		Assert.IsFalse(KeyStroke.TryParse(text, out KeyStroke stroke));
		Assert.IsFalse(stroke.IsInitialized);
	}

	[TestMethod]
	public void TryParse_AChordOfBothKinds_ReadsEachStrokeByItsKind()
	{
		Assert.IsTrue(KeyChord.TryParse("Control+K, [W]", out KeyChord chord));

		Assert.AreEqual(2, chord.StrokeCount);
		Assert.AreEqual(new KeyStroke(KeyCode.K, KeyModifiers.Control), chord.Strokes[0]);
		Assert.AreEqual(new KeyStroke(KeyCode.W, KeyModifiers.None, KeyStrokeKind.Position), chord.Strokes[1]);
		Assert.AreEqual("Control+K, [W]", chord.ToString());
	}

	/// <summary>
	/// A profile that labels the left bracket key with a bracket still reads that key, and a bracketed canonical name
	/// is still a place.
	/// </summary>
	[TestMethod]
	public void CreateParser_OverAProfileThatLabelsTheBracketKeys_KeepsBothReadings()
	{
		KeyTextParser parser = KeyDisplayProfile.Windows.CreateParser();

		Assert.IsTrue(parser.TryParseStroke("Ctrl+[", out KeyStroke leftBracket));
		Assert.AreEqual(new KeyStroke(KeyCode.LeftBracket, KeyModifiers.Control), leftBracket);

		Assert.IsTrue(parser.TryParseStroke("Ctrl+[LeftBracket]", out KeyStroke place));
		Assert.AreEqual(new KeyStroke(KeyCode.LeftBracket, KeyModifiers.Control, KeyStrokeKind.Position), place);

		Assert.IsFalse(parser.TryParseStroke("Ctrl+[,]", out _), "A bracket around a label of the profile is no stroke by position.");

		Assert.IsTrue(parser.TryParseChord("Ctrl+[ ]", out KeyChord chord));
		Assert.AreEqual(2, chord.StrokeCount, "The text still reads as the left bracket and the right bracket.");
	}
}
