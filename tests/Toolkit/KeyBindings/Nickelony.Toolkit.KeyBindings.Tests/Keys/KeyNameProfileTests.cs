using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Covers the per-language names of the modifiers and the named keys.</summary>
[TestClass]
public sealed class KeyNameProfileTests
{
	public static IEnumerable<object[]> Languages =>
		[
			["de"],
			["fr"],
			["es"],
			["it"],
			["pl"],
		];

	[TestMethod]
	[DynamicData(nameof(Languages))]
	public void ForCulture_AListedLanguage_NamesModifiersAndKeys(string language)
	{
		KeyNameProfile profile = KeyNameProfile.ForCulture(new CultureInfo(language));

		Assert.AreNotSame(KeyNameProfile.Neutral, profile);

		Assert.IsNotEmpty(profile.KeyNames);
	}

	[TestMethod]
	[DataRow("de-DE", "de-AT")]
	[DataRow("de-DE", "de-CH")]
	[DataRow("fr-FR", "fr-CA")]
	[DataRow("es-ES", "es-MX")]
	[DataRow("pl-PL", "pl")]
	public void ForCulture_RegionsOfOneLanguage_ShareOneProfile(string first, string second) =>
		Assert.AreSame(KeyNameProfile.ForCulture(new CultureInfo(first)), KeyNameProfile.ForCulture(new CultureInfo(second)));

	[TestMethod]
	[DataRow("en-US")]
	[DataRow("en-GB")]
	[DataRow("ja-JP")]
	[DataRow("ru-RU")]
	[DataRow("")]
	public void ForCulture_AnUnlistedCulture_ReturnsTheNeutralProfile(string culture) =>
		Assert.AreSame(KeyNameProfile.Neutral, KeyNameProfile.ForCulture(new CultureInfo(culture)));

	[TestMethod]
	public void ForCulture_NullCulture_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => KeyNameProfile.ForCulture(null!));

	[TestMethod]
	public void Neutral_NamesNothing()
	{
		Assert.IsEmpty(KeyNameProfile.Neutral.ModifierNames);
		Assert.IsEmpty(KeyNameProfile.Neutral.KeyNames);
	}

	[TestMethod]
	[DataRow("fr", KeyModifiers.Control)]
	[DataRow("es", KeyModifiers.Control)]
	[DataRow("it", KeyModifiers.Control)]
	[DataRow("pl", KeyModifiers.Control)]
	[DataRow("de", KeyModifiers.Alt)]
	public void ForCulture_AModifierThatTheLanguageSpellsLikeTheNeutralWord_IsNotNamed(string language, KeyModifiers modifier) =>
		Assert.DoesNotContain(modifier, KeyNameProfile.ForCulture(new CultureInfo(language)).ModifierNames.Keys);

	[TestMethod]
	[DataRow("de", "de")]
	[DataRow("de-AT", "de")]
	[DataRow("PL_pl", "pl")]
	[DataRow("fr-CA", "fr")]
	public void ForLanguage_ATag_PicksTheLanguageBeforeTheFirstSeparator(string tag, string language) =>
		Assert.AreSame(KeyNameProfile.ForCulture(new CultureInfo(language)), KeyNameProfile.ForLanguage(tag));

	[TestMethod]
	[DataRow("")]
	[DataRow("en-US")]
	[DataRow("xx")]
	[DataRow("-de")]
	public void ForLanguage_AnUnlistedOrEmptyTag_ReturnsTheNeutralProfile(string tag) =>
		Assert.AreSame(KeyNameProfile.Neutral, KeyNameProfile.ForLanguage(tag));

	[TestMethod]
	public void ForLanguage_NullTag_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => KeyNameProfile.ForLanguage(null!));

	[TestMethod]
	public void Equals_TwoProfilesWithTheSameNamesInAnyOrder_AreEqualWithOneHashCode()
	{
		var first = new KeyNameProfile(
			new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = "Strg", [KeyModifiers.Shift] = "Umschalt" },
			new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Entf", [KeyCode.Insert] = "Einfg" }
		);

		var second = new KeyNameProfile(
			new Dictionary<KeyModifiers, string> { [KeyModifiers.Shift] = "Umschalt", [KeyModifiers.Control] = "Strg" },
			new Dictionary<KeyCode, string> { [KeyCode.Insert] = "Einfg", [KeyCode.Delete] = "Entf" }
		);

		Assert.AreEqual(first, second);
		Assert.IsTrue(first.Equals((object)second));
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_ANameThatDiffersInCase_IsAnotherProfile()
	{
		var upper = new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string> { [KeyCode.Delete] = "ENTF" });
		var title = new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Entf" });

		Assert.AreNotEqual(upper, title);
		Assert.AreNotEqual(KeyNameProfile.Neutral, title);
		Assert.IsFalse(title.Equals(null));
		Assert.AreEqual(KeyNameProfile.Neutral, new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string>()));
	}

	[TestMethod]
	public void ForCulture_German_SpellsTheWindowsWords()
	{
		KeyNameProfile german = KeyNameProfile.ForCulture(new CultureInfo("de-DE"));

		Assert.AreEqual("Strg", german.ModifierNames[KeyModifiers.Control]);
		Assert.AreEqual("Umschalt", german.ModifierNames[KeyModifiers.Shift]);
		Assert.AreEqual("Entf", german.KeyNames[KeyCode.Delete]);
		Assert.AreEqual("Einfg", german.KeyNames[KeyCode.Insert]);
		Assert.AreEqual("Pos1", german.KeyNames[KeyCode.Home]);
		Assert.AreEqual("Bild auf", german.KeyNames[KeyCode.PageUp]);
	}

	[TestMethod]
	public void ForCulture_FrenchAndPolish_SpellTheirOwnWords()
	{
		KeyNameProfile french = KeyNameProfile.ForCulture(new CultureInfo("fr-FR"));
		KeyNameProfile polish = KeyNameProfile.ForCulture(new CultureInfo("pl-PL"));

		Assert.AreEqual("Maj", french.ModifierNames[KeyModifiers.Shift]);
		Assert.AreEqual("Suppr", french.KeyNames[KeyCode.Delete]);
		Assert.AreEqual("Spacja", polish.KeyNames[KeyCode.Space]);
	}

	/// <summary>
	/// A name that another key of the canonical grammar already spells would read back as that key, so a table never
	/// repeats a canonical name for a different key or modifier.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(Languages))]
	public void ForCulture_EveryName_NeverReadsAsAnotherCanonicalKeyOrModifier(string language)
	{
		KeyNameProfile profile = KeyNameProfile.ForCulture(new CultureInfo(language));

		foreach ((KeyModifiers modifier, string name) in profile.ModifierNames)
		{
			if (KeyStroke.TryParse(name + "+S", out KeyStroke stroke))
				Assert.AreEqual(modifier, stroke.Modifiers, $"{language}: '{name}' is a canonical name of another modifier.");
		}

		foreach ((KeyCode key, string name) in profile.KeyNames)
		{
			if (KeyStroke.TryParse(name, out KeyStroke stroke))
				Assert.AreEqual(key, stroke.Key, $"{language}: '{name}' is a canonical name of another key.");
		}
	}

	[TestMethod]
	public void Constructor_CopiesTheDictionaries()
	{
		var modifierNames = new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = "Strg" };
		var keyNames = new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Entf" };

		var profile = new KeyNameProfile(modifierNames, keyNames);

		modifierNames[KeyModifiers.Control] = "Changed";
		keyNames[KeyCode.Delete] = "Changed";

		Assert.AreEqual("Strg", profile.ModifierNames[KeyModifiers.Control]);
		Assert.AreEqual("Entf", profile.KeyNames[KeyCode.Delete]);
	}

	[TestMethod]
	public void Constructor_NullDictionary_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyNameProfile(null!, new Dictionary<KeyCode, string>()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new KeyNameProfile(new Dictionary<KeyModifiers, string>(), null!));
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow((KeyModifiers)64)]
	public void Constructor_AModifierThatIsNotOneDefinedFlag_Throws(KeyModifiers modifier) =>
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(new Dictionary<KeyModifiers, string> { [modifier] = "Name" }, new Dictionary<KeyCode, string>())
		);

	[TestMethod]
	public void Constructor_AnUndefinedKey_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string> { [(KeyCode)9999] = "Name" })
		);

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	[DataRow(null)]
	public void Constructor_ABlankName_Throws(string? name)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = name! }, new Dictionary<KeyCode, string>())
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string> { [KeyCode.Delete] = name! })
		);
	}

	[TestMethod]
	public void Constructor_TwoKeysWithOneNameWithoutRegardToCase_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(
				new Dictionary<KeyModifiers, string>(),
				new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Entf", [KeyCode.Insert] = "ENTF" }
			)
		);

	[TestMethod]
	public void Constructor_TwoModifiersWithOneName_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyNameProfile(
				new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = "Strg", [KeyModifiers.Shift] = "strg" },
				new Dictionary<KeyCode, string>()
			)
		);
}
