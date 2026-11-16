using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Tests.KeyChordTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers which strokes and chords name one key under a layout: the table of the key position design,
/// one layout at a time.
/// </summary>
[TestClass]
public sealed class LayoutPairingRulesTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyStroke Character(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers);

	/// <summary>
	/// The place Z holds Z on QWERTY, W on AZERTY and Y on QWERTZ, so the proposal Control+[Z]
	/// collides with a different stroke by character on each.
	/// </summary>
	[TestMethod]
	[DataRow("Qwerty", KeyCode.Z, true)]
	[DataRow("Qwerty", KeyCode.W, false)]
	[DataRow("Qwerty", KeyCode.Y, false)]
	[DataRow("Azerty", KeyCode.Z, false)]
	[DataRow("Azerty", KeyCode.W, true)]
	[DataRow("Azerty", KeyCode.Y, false)]
	[DataRow("Qwertz", KeyCode.Z, false)]
	[DataRow("Qwertz", KeyCode.W, false)]
	[DataRow("Qwertz", KeyCode.Y, true)]
	public void NameSameKey_ThePlaceZAgainstAStrokeByCharacter_FollowsTheLayout(string layoutName, KeyCode character, bool expected)
	{
		KeyLayout layout = GetLayout(layoutName);

		Assert.AreEqual(expected, LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Character(character), layout));
		Assert.AreEqual(expected, LayoutPairingRules.NameSameKey(Character(character), Position(KeyCode.Z), layout), "The pairing is symmetric.");
	}

	[TestMethod]
	public void NameSameKey_TwoStrokesByCharacter_NeedEqualKeys()
	{
		Assert.IsTrue(LayoutPairingRules.NameSameKey(Character(KeyCode.Z), Character(KeyCode.Z), TestKeyLayouts.Azerty));
		Assert.IsFalse(LayoutPairingRules.NameSameKey(Character(KeyCode.Z), Character(KeyCode.W), TestKeyLayouts.Azerty));
	}

	[TestMethod]
	public void NameSameKey_TwoStrokesByPosition_NeedEqualPlaces()
	{
		Assert.IsTrue(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Position(KeyCode.Z), TestKeyLayouts.Azerty));
		Assert.IsFalse(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Position(KeyCode.W), TestKeyLayouts.Azerty));
	}

	/// <summary>
	/// Two places can hold one key on an unusual layout, and a conflict between them would be false,
	/// because they are two places.
	/// </summary>
	[TestMethod]
	public void NameSameKey_TwoPlacesThatTheLayoutMapsToOneKey_AreNotTheSameKey()
	{
		Assert.IsFalse(LayoutPairingRules.NameSameKey(Position(KeyCode.Q), Position(KeyCode.A), TestKeyLayouts.TwoPlacesOneKey));

		Assert.IsFalse(
			LayoutPairingRules.ChordsPair(new KeyChord(Position(KeyCode.Q)), new KeyChord(Position(KeyCode.A)), TestKeyLayouts.TwoPlacesOneKey)
		);
	}

	[TestMethod]
	public void NameSameKey_DifferentModifiers_AreNeverTheSameKey()
	{
		Assert.IsFalse(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Character(KeyCode.Z, KeyModifiers.Alt), TestKeyLayouts.Qwerty));
		Assert.IsFalse(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Position(KeyCode.Z, KeyModifiers.Alt), TestKeyLayouts.Qwerty));
	}

	/// <summary>
	/// A place that the layout does not know stays positional, so it names the same key only as the same place.
	/// </summary>
	[TestMethod]
	public void NameSameKey_APlaceTheLayoutDoesNotKnow_PairsOnlyWithTheSamePlace()
	{
		var layout = new KeyLayout(new Dictionary<KeyCode, KeyCode>(), new Dictionary<KeyCode, string>());

		Assert.IsFalse(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Character(KeyCode.Z), layout));
		Assert.IsTrue(LayoutPairingRules.NameSameKey(Position(KeyCode.Z), Position(KeyCode.Z), layout));
	}

	[TestMethod]
	public void ChordsPair_NeedTheSameNumberOfStrokesAndEachPairNamingOneKey()
	{
		KeyChord byPosition = new(Character(KeyCode.K), Position(KeyCode.W));
		KeyChord byCharacter = new(Character(KeyCode.K), Character(KeyCode.Z));

		Assert.IsTrue(LayoutPairingRules.ChordsPair(byPosition, byCharacter, TestKeyLayouts.Azerty));
		Assert.IsFalse(LayoutPairingRules.ChordsPair(byPosition, byCharacter, TestKeyLayouts.Qwerty));
		Assert.IsFalse(LayoutPairingRules.ChordsPair(byPosition, new KeyChord(Character(KeyCode.K)), TestKeyLayouts.Azerty));
	}

	[TestMethod]
	public void IsStrictPrefixOf_UsesThePairing()
	{
		KeyChord prefix = new(Position(KeyCode.W));
		KeyChord longer = new(Character(KeyCode.Z), Character(KeyCode.S));

		Assert.IsTrue(LayoutPairingRules.IsStrictPrefixOf(prefix, longer, TestKeyLayouts.Azerty));
		Assert.IsFalse(LayoutPairingRules.IsStrictPrefixOf(prefix, longer, TestKeyLayouts.Qwerty));
		Assert.IsFalse(LayoutPairingRules.IsStrictPrefixOf(longer, longer, TestKeyLayouts.Azerty), "A chord is no strict prefix of itself.");
	}

	[TestMethod]
	public void Normalize_ReplacesEachPlaceTheLayoutKnowsByTheStrokeByCharacterOfItsKey()
	{
		KeyChord chord = new(Position(KeyCode.W), Character(KeyCode.S, KeyModifiers.None));

		Assert.AreEqual(
			new KeyChord(Character(KeyCode.Z), Character(KeyCode.S, KeyModifiers.None)),
			LayoutPairingRules.Normalize(chord, TestKeyLayouts.Azerty)
		);

		Assert.AreEqual(
			new KeyChord(Character(KeyCode.W), Character(KeyCode.S, KeyModifiers.None)),
			LayoutPairingRules.Normalize(chord, TestKeyLayouts.Qwerty)
		);
	}

	[TestMethod]
	public void Normalize_AChordWithoutAPlace_IsReturnedAsItIs()
	{
		KeyChord chord = Chord(KeyCode.S);

		Assert.AreEqual(chord, LayoutPairingRules.Normalize(chord, TestKeyLayouts.Azerty));
		Assert.IsFalse(LayoutPairingRules.ContainsPosition(chord));
		Assert.IsTrue(LayoutPairingRules.ContainsPosition(new KeyChord(Position(KeyCode.S))));
	}

	private static KeyLayout GetLayout(string name)
	{
		return name switch
		{
			"Azerty" => TestKeyLayouts.Azerty,
			"Qwertz" => TestKeyLayouts.Qwertz,
			_ => TestKeyLayouts.Qwerty,
		};
	}
}
