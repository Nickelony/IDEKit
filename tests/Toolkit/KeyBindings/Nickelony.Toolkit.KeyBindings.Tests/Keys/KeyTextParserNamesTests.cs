using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the reading of typed and displayed text in the words of a language, through the culture overloads of
/// <see cref="KeyStroke.TryParse(string?, KeyNameProfile, out KeyStroke)"/> and
/// <see cref="KeyChord.TryParse(string?, KeyNameProfile, out KeyChord)"/>, and through <see cref="KeyTextParser"/>.
/// </summary>
[TestClass]
public sealed class KeyTextParserNamesTests
{
	private static readonly KeyNameProfile s_german = KeyNameProfile.ForCulture(new CultureInfo("de-DE"));
	private static readonly KeyNameProfile s_french = KeyNameProfile.ForCulture(new CultureInfo("fr-FR"));

	private static readonly KeyModifiers[] s_modifierSets =
	[
		KeyModifiers.None,
		KeyModifiers.Control,
		KeyModifiers.Shift,
		KeyModifiers.Alt,
		KeyModifiers.Meta,
		KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta,
	];

	public static IEnumerable<object[]> Languages =>
		[
			["de-DE"],
			["fr-FR"],
			["es-ES"],
			["it-IT"],
			["pl-PL"],
		];

	public static IEnumerable<object[]> Presets =>
		[
			["Default", KeyDisplayProfile.Default],
			["Windows", KeyDisplayProfile.Windows],
			["Linux", KeyDisplayProfile.Linux],
			["MacOS", KeyDisplayProfile.MacOS],
		];

	[TestMethod]
	[DataRow("Strg+Umschalt+S", KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow("strg + entf", KeyCode.Delete, KeyModifiers.Control)]
	[DataRow("Umschalt+Einfg", KeyCode.Insert, KeyModifiers.Shift)]
	[DataRow("Alt+Bild auf", KeyCode.PageUp, KeyModifiers.Alt)]
	[DataRow("Pos1", KeyCode.Home, KeyModifiers.None)]
	public void TryParse_German_ReadsTheWordsOfTheLanguage(string text, KeyCode key, KeyModifiers modifiers)
	{
		Assert.IsTrue(KeyStroke.TryParse(text, s_german, out KeyStroke stroke), text);
		Assert.AreEqual(new KeyStroke(key, modifiers), stroke);
	}

	[TestMethod]
	[DataRow("Ctrl+Shift+S")]
	[DataRow("Control+Delete")]
	[DataRow("ctrl+delete")]
	[DataRow("Alt+PageUp")]
	public void TryParse_German_StillReadsTheCanonicalNames(string text) => Assert.IsTrue(KeyStroke.TryParse(text, s_german, out _), text);

	[TestMethod]
	public void TryParse_French_ReadsTheWordsOfTheLanguage()
	{
		Assert.IsTrue(KeyStroke.TryParse("Ctrl+Maj+Suppr", s_french, out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift), stroke);

		Assert.IsTrue(KeyStroke.TryParse("Alt+Retour arrière", s_french, out KeyStroke backspace));
		Assert.AreEqual(new KeyStroke(KeyCode.Backspace, KeyModifiers.Alt), backspace);
	}

	[TestMethod]
	[DataRow("es-ES", "Mayús+Supr", KeyCode.Delete, KeyModifiers.Shift)]
	[DataRow("es-ES", "Ctrl+Re Pág", KeyCode.PageUp, KeyModifiers.Control)]
	[DataRow("it-IT", "Maiusc+Canc", KeyCode.Delete, KeyModifiers.Shift)]
	[DataRow("pl-PL", "Ctrl+Spacja", KeyCode.Space, KeyModifiers.Control)]
	[DataRow("pl-PL", "Shift+Page Down", KeyCode.PageDown, KeyModifiers.Shift)]
	public void TryParse_OtherLanguages_ReadTheWordsOfTheLanguage(string culture, string text, KeyCode key, KeyModifiers modifiers)
	{
		Assert.IsTrue(KeyStroke.TryParse(text, KeyNameProfile.ForCulture(new CultureInfo(culture)), out KeyStroke stroke), text);
		Assert.AreEqual(new KeyStroke(key, modifiers), stroke);
	}

	[TestMethod]
	public void TryParse_TheWordsOfAnotherLanguage_AreNotRead()
	{
		Assert.IsFalse(KeyStroke.TryParse("Strg+S", s_french, out _));
		Assert.IsFalse(KeyStroke.TryParse("Strg+S", KeyNameProfile.Neutral, out _));
		Assert.IsFalse(KeyStroke.TryParse("Maj+Suppr", s_german, out _));
	}

	[TestMethod]
	[DataRow("en-US")]
	[DataRow("ja-JP")]
	[DataRow("")]
	public void TryParse_AnUnlistedCulture_ReadsTheCanonicalNamesOnly(string culture)
	{
		KeyNameProfile info = KeyNameProfile.ForCulture(new CultureInfo(culture));

		Assert.IsTrue(KeyStroke.TryParse("Ctrl+Shift+Delete", info, out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift), stroke);
		Assert.IsFalse(KeyStroke.TryParse("Strg+Entf", info, out _));
	}

	[TestMethod]
	public void TryParse_ABrokenText_IsRefusedInTheLanguage()
	{
		Assert.IsFalse(KeyStroke.TryParse(null, s_german, out _));
		Assert.IsFalse(KeyStroke.TryParse("", s_german, out _));
		Assert.IsFalse(KeyStroke.TryParse("Strg+", s_german, out _));
		Assert.IsFalse(KeyStroke.TryParse("S+Strg", s_german, out _));
	}

	[TestMethod]
	public void TryParse_AChord_ReadsEachStrokeInTheLanguage()
	{
		Assert.IsTrue(KeyChord.TryParse("Strg+K Strg+S", s_german, out KeyChord chord));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.Control)), chord);

		Assert.IsTrue(KeyChord.TryParse("Strg+K, Ctrl+Entf", s_german, out KeyChord mixed), "The words of both spellings can mix.");
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.Delete, KeyModifiers.Control)), mixed);
	}

	[TestMethod]
	public void TryParse_NullNames_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyStroke.TryParse("Ctrl+S", (KeyNameProfile)null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyChord.TryParse("Ctrl+S", (KeyNameProfile)null!, out _));
	}

	/// <summary>
	/// The text that a formatter of a language writes for a stroke is the text its parser reads back as the same stroke,
	/// for every key, every preset and every language.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(Languages))]
	public void EveryStrokeALanguageRenders_ReadsBackThroughTheParserOfThatLanguage(string culture)
	{
		var info = new CultureInfo(culture);

		foreach (object[] preset in Presets)
		{
			var profile = (KeyDisplayProfile)preset[1] with { Names = KeyNameProfile.ForCulture(info) };
			var formatter = new DesktopKeyDisplayTextFormatter(profile);
			KeyTextParser parser = profile.CreateParser();

			foreach (KeyCode key in Enum.GetValues<KeyCode>())
			{
				foreach (KeyModifiers modifiers in s_modifierSets)
				{
					if (!KeyStroke.TryCreate(key, modifiers, out KeyStroke stroke))
						continue;

					string text = formatter.GetDisplayText(stroke);

					Assert.IsTrue(parser.TryParseStroke(text, out KeyStroke readBack), $"{culture} {preset[0]}: '{text}' does not parse.");
					Assert.AreEqual(stroke, readBack, $"{culture} {preset[0]}: '{text}' reads as {readBack}.");
				}
			}
		}
	}

	/// <summary>
	/// The parser of a language also reads what the profile writes without a culture, so a saved display text
	/// of an earlier language still reads.
	/// </summary>
	[TestMethod]
	[DynamicData(nameof(Languages))]
	public void EveryStrokeAProfileRendersWithoutACulture_ReadsBackThroughTheParserOfALanguage(string culture)
	{
		var info = new CultureInfo(culture);

		foreach (object[] preset in Presets)
		{
			var plain = (KeyDisplayProfile)preset[1];
			var profile = plain with { Names = KeyNameProfile.ForCulture(info) };
			var formatter = new DesktopKeyDisplayTextFormatter(plain);
			KeyTextParser parser = profile.CreateParser();

			foreach (KeyCode key in Enum.GetValues<KeyCode>())
			{
				foreach (KeyModifiers modifiers in s_modifierSets)
				{
					if (!KeyStroke.TryCreate(key, modifiers, out KeyStroke stroke))
						continue;

					string text = formatter.GetDisplayText(stroke);

					Assert.IsTrue(parser.TryParseStroke(text, out KeyStroke readBack), $"{culture} {preset[0]}: '{text}' does not parse.");
					Assert.AreEqual(stroke, readBack, $"{culture} {preset[0]}: '{text}' reads as {readBack}.");
				}
			}
		}
	}

	[TestMethod]
	public void EveryChordALanguageRenders_ReadsBackThroughTheParserOfThatLanguage()
	{
		KeyCode[] tricky = [KeyCode.Delete, KeyCode.PageUp, KeyCode.Backspace, KeyCode.Home, KeyCode.Space, KeyCode.Enter];

		foreach (object[] language in Languages)
		{
			var info = new CultureInfo((string)language[0]);

			KeyDisplayProfile profile = KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(info) };
			var formatter = new DesktopKeyDisplayTextFormatter(profile);
			KeyTextParser parser = profile.CreateParser();

			foreach (KeyCode first in tricky)
			{
				foreach (KeyCode second in tricky)
				{
					var chord = new KeyChord(new KeyStroke(first, KeyModifiers.Control), new KeyStroke(second, KeyModifiers.Shift));
					string text = formatter.GetDisplayText(chord);

					Assert.IsTrue(parser.TryParseChord(text, out KeyChord readBack), $"{language[0]}: '{text}' does not parse.");
					Assert.AreEqual(chord, readBack, $"{language[0]}: '{text}' reads as {readBack}.");
				}
			}
		}
	}

	[TestMethod]
	public void WithNames_AddsTheNamesAndKeepsTheCanonicalOnes()
	{
		KeyTextParser parser = KeyTextParser.Canonical.WithNames(s_german);

		Assert.IsTrue(parser.TryParseStroke("Strg+Entf", out KeyStroke german));
		Assert.IsTrue(parser.TryParseStroke("Ctrl+Delete", out KeyStroke canonical));
		Assert.AreEqual(german, canonical);
		Assert.IsFalse(KeyTextParser.Canonical.TryParseStroke("Strg+Entf", out _), "The parser it came from reads no German.");
	}

	[TestMethod]
	public void WithNames_NamesOfAHostOrALayout_AreRead()
	{
		var names = new KeyNameProfile(
			new Dictionary<KeyModifiers, string> { [KeyModifiers.Alt] = "Option" },
			new Dictionary<KeyCode, string> { [KeyCode.Left] = "Pfeil links" }
		);

		Assert.IsTrue(KeyTextParser.Canonical.WithNames(names).TryParseStroke("Option+Pfeil links", out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Left, KeyModifiers.Alt), stroke);
	}

	[TestMethod]
	public void WithNames_TheNeutralProfile_ReturnsTheSameParser() =>
		Assert.AreSame(KeyTextParser.Canonical, KeyTextParser.Canonical.WithNames(KeyNameProfile.Neutral));

	[TestMethod]
	public void WithNames_NullNames_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => KeyTextParser.Canonical.WithNames(null!));

	[TestMethod]
	public void CreateParser_NamesOfTheProfile_AreReadAlongsideItsOwnText()
	{
		KeyTextParser parser = (KeyDisplayProfile.Windows with { Names = s_german }).CreateParser();

		Assert.IsTrue(parser.TryParseStroke("Strg+Entf", out KeyStroke german));
		Assert.IsTrue(parser.TryParseStroke("Ctrl+Delete", out KeyStroke english));
		Assert.AreEqual(german, english);
		Assert.IsFalse(KeyDisplayProfile.Windows.CreateParser().TryParseStroke("Strg+Entf", out _), "A profile without names reads no German.");
	}

	[TestMethod]
	public void CreateParser_TwoKeysThatTheNamesSpellAlike_Throws()
	{
		var names = new KeyNameProfile(new Dictionary<KeyModifiers, string>(), new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Home" });

		Assert.ThrowsExactly<InvalidOperationException>((KeyDisplayProfile.Windows with { Names = names }).CreateParser);
	}
}
