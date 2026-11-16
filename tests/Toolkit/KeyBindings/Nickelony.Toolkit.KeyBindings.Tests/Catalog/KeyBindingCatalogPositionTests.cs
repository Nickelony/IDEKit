namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the check of the catalog defaults under US QWERTY, where a stroke by position names its own key.
/// </summary>
[TestClass]
public sealed class KeyBindingCatalogPositionTests
{
	private static KeyStroke Position(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers, KeyStrokeKind.Position);

	private static KeyStroke Character(KeyCode key, KeyModifiers modifiers = KeyModifiers.Control) => new(key, modifiers);

	private static KeyBindingDescriptor Describe(string commandId, params KeyChord[] defaults) =>
		new(commandId, KeyBindingRemappingPolicy.Remappable, defaults);

	/// <summary>
	/// The catalog ships to every layout, and a default must not rely on the tie-break between the two readings
	/// of a press.
	/// </summary>
	[TestMethod]
	public void Constructor_ADefaultByPositionBesideTheSameKeyByCharacter_IsRefused()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyBindingCatalog([Describe("A", Character(KeyCode.K)), Describe("B", Position(KeyCode.K))])
		);

		Assert.Contains("Control+[K]", exception.Message);
	}

	[TestMethod]
	public void Constructor_ADefaultByCharacterBesideTheSameKeyByPosition_IsRefused()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyBindingCatalog([Describe("A", Position(KeyCode.K)), Describe("B", Character(KeyCode.K))])
		);
	}

	[TestMethod]
	public void Constructor_TheSamePlaceTwice_IsRefused()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyBindingCatalog([Describe("A", Position(KeyCode.K)), Describe("B", Position(KeyCode.K))])
		);
	}

	[TestMethod]
	public void Constructor_DefaultsThatNameDifferentKeysUnderUsQwerty_AreAccepted()
	{
		var catalog = new KeyBindingCatalog([
			Describe("A", Position(KeyCode.Z)),
			Describe("B", Character(KeyCode.W)),
			Describe("C", Position(KeyCode.Z, KeyModifiers.Alt)),
		]);

		Assert.HasCount(3, catalog.Descriptors);
	}

	[TestMethod]
	public void Constructor_ADefaultByPositionThatIsAPrefixOfAnotherByCharacter_IsRefused()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyBindingCatalog([Describe("A", Position(KeyCode.K)), Describe("B", new KeyChord(Character(KeyCode.K), Character(KeyCode.S)))])
		);

		Assert.Contains("prefix", exception.Message);
	}

	[TestMethod]
	public void Constructor_TheSameChordByPositionInTwoContexts_IsAccepted()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor("A", KeyBindingRemappingPolicy.Remappable, Position(KeyCode.W)) { Context = "geometry" },
			new KeyBindingDescriptor("B", KeyBindingRemappingPolicy.Remappable, Character(KeyCode.W)) { Context = "texture" },
		]);

		Assert.HasCount(2, catalog.Descriptors);
	}
}
