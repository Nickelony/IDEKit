using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the words of a language in <see cref="DesktopKeyDisplayTextFormatter"/>: which culture selects them, and what
/// the display profile keeps.
/// </summary>
[TestClass]
public sealed class DesktopKeyDisplayTextFormatterNamesTests
{
	private static readonly CultureInfo s_german = new("de-DE");
	private static readonly CultureInfo s_french = new("fr-FR");
	private static readonly CultureInfo s_polish = new("pl-PL");

	private static string Render(DesktopKeyDisplayTextFormatter formatter, KeyCode key, KeyModifiers modifiers) =>
		formatter.GetDisplayText(new KeyStroke(key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.S, KeyModifiers.Control, "Strg+S")]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Strg+Umschalt+Entf")]
	[DataRow(KeyCode.Insert, KeyModifiers.Shift, "Umschalt+Einfg")]
	[DataRow(KeyCode.Home, KeyModifiers.None, "Pos1")]
	[DataRow(KeyCode.PageUp, KeyModifiers.Alt, "Alt+Bild auf")]
	[DataRow(KeyCode.Backspace, KeyModifiers.None, "Rücktaste")]
	[DataRow(KeyCode.Enter, KeyModifiers.Control, "Strg+Eingabe")]
	public void GetDisplayText_German_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german), key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Maj+Suppr")]
	[DataRow(KeyCode.Enter, KeyModifiers.Alt, "Alt+Entrée")]
	[DataRow(KeyCode.Space, KeyModifiers.Control, "Ctrl+Espace")]
	[DataRow(KeyCode.End, KeyModifiers.None, "Fin")]
	public void GetDisplayText_French_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_french), key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.Space, KeyModifiers.Control, "Ctrl+Spacja")]
	[DataRow(KeyCode.PageDown, KeyModifiers.Control, "Ctrl+Page Down")]
	[DataRow(KeyCode.Delete, KeyModifiers.None, "Delete")]
	public void GetDisplayText_Polish_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_polish), key, modifiers));

	[TestMethod]
	[DataRow("es-ES", KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Mayús+Supr")]
	[DataRow("es-ES", KeyCode.PageDown, KeyModifiers.None, "Av Pág")]
	[DataRow("it-IT", KeyCode.Delete, KeyModifiers.Shift, "Maiusc+Canc")]
	[DataRow("it-IT", KeyCode.Enter, KeyModifiers.None, "Invio")]
	public void GetDisplayText_SpanishAndItalian_WriteTheWordsOfTheLanguage(string culture, KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, new CultureInfo(culture)), key, modifiers));

	[TestMethod]
	public void GetDisplayText_AKeyOrModifierTheLanguageDoesNotName_KeepsTheTextOfTheProfile()
	{
		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german);

		Assert.AreEqual("Win+S", Render(formatter, KeyCode.S, KeyModifiers.Meta));
		Assert.AreEqual("Esc", Render(formatter, KeyCode.Escape, KeyModifiers.None));
		Assert.AreEqual("Num 5", Render(formatter, KeyCode.NumPad5, KeyModifiers.None));
		Assert.AreEqual("F9", Render(formatter, KeyCode.F9, KeyModifiers.None));
		Assert.AreEqual("Double Ctrl", Render(formatter, KeyCode.ControlDoubleTap, KeyModifiers.None), "A gesture word is the profile's.");
	}

	/// <summary>
	/// The culture names the words that the display profile spells; a platform that writes glyphs keeps them.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_MacOsProfile_KeepsItsGlyphsAndItsKeyTexts()
	{
		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.MacOS, s_german);

		Assert.AreEqual("⌃⇧S", Render(formatter, KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("⌘Pos1", Render(formatter, KeyCode.Home, KeyModifiers.Meta), "A key the profile does not spell takes the name.");
		Assert.AreEqual("⌃Forward Delete", Render(formatter, KeyCode.Delete, KeyModifiers.Control), "A text override of the profile wins.");
		Assert.AreEqual("Delete", Render(formatter, KeyCode.Backspace, KeyModifiers.None), "A text override of the profile wins.");
	}

	[TestMethod]
	public void GetDisplayText_DefaultProfile_WritesTheNamesOverTheCanonicalWords()
	{
		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Default, s_german);

		Assert.AreEqual("Strg+Umschalt+Entf", Render(formatter, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Meta+Pos1", Render(formatter, KeyCode.Home, KeyModifiers.Meta));
	}

	[TestMethod]
	public void GetDisplayText_LabelOverridesOfTheProfile_WinOverTheNames()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			KeyLabelOverride = key => key == KeyCode.Delete ? "Del" : null,
			ModifierLabelOverride = modifier => modifier == KeyModifiers.Control ? "Ctl" : null,
		};

		var formatter = new DesktopKeyDisplayTextFormatter(profile, s_german);

		Assert.AreEqual("Ctl+Umschalt+Del", Render(formatter, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Ctl+Einfg", Render(formatter, KeyCode.Insert, KeyModifiers.Control), "A key the delegate skips takes the name.");
	}

	[TestMethod]
	public void GetDisplayText_TextOverrideAndChosenLabelOfTheProfile_WinOverTheNames()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			ControlLabel = "Ctl",
			KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.Delete] = "Rem" },
		};

		var formatter = new DesktopKeyDisplayTextFormatter(profile, s_german);

		Assert.AreEqual("Ctl+Umschalt+Rem", Render(formatter, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Ctl+Einfg", Render(formatter, KeyCode.Insert, KeyModifiers.Control));
	}

	[TestMethod]
	public void GetDisplayText_AGesture_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual(
			"Strg+Click",
			Render(new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german), KeyCode.MouseLeft, KeyModifiers.Control)
		);

	[TestMethod]
	public void GetDisplayText_AStrokeByPositionWithoutALayout_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual(
			"Strg+[W]",
			new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german).GetDisplayText(
				new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position)
			)
		);

	[TestMethod]
	public void GetDisplayText_Chord_JoinsTheStrokesInTheLanguage()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.Delete, KeyModifiers.Control));

		Assert.AreEqual("Strg+K, Strg+Entf", new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german).GetDisplayText(chord));
	}

	/// <summary>An unlisted culture, and a formatter given no culture, write the words of the profile for every key.</summary>
	[TestMethod]
	[DataRow("en-US")]
	[DataRow("ja-JP")]
	[DataRow("")]
	public void GetDisplayText_AnUnlistedCulture_WritesTheTextOfTheProfileForEveryKey(string culture)
	{
		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, new CultureInfo(culture));
		var plain = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows);

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			foreach (KeyModifiers modifiers in new[] { KeyModifiers.None, KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt })
			{
				if (!KeyStroke.TryCreate(key, modifiers, out KeyStroke stroke))
					continue;

				Assert.AreEqual(plain.GetDisplayText(stroke), formatter.GetDisplayText(stroke), $"{key} with {modifiers}");
			}
		}
	}

	[TestMethod]
	public void GetDisplayText_NamesOfAHost_ReplaceTheWordsTheyName()
	{
		var names = new KeyNameProfile(
			new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = "Ctl" },
			new Dictionary<KeyCode, string> { [KeyCode.Left] = "Pfeil links" }
		);

		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, names);

		Assert.AreEqual("Ctl+Pfeil links", Render(formatter, KeyCode.Left, KeyModifiers.Control));
		Assert.AreEqual("Shift+Right", Render(formatter, KeyCode.Right, KeyModifiers.Shift));
	}

	[TestMethod]
	public void Names_DependsOnTheConstructor()
	{
		Assert.AreSame(KeyNameProfile.Neutral, new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows).Names);
		Assert.AreSame(KeyNameProfile.ForCulture(s_german), new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, s_german).Names);
	}

	[TestMethod]
	public void Constructor_NullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new DesktopKeyDisplayTextFormatter(null!, s_german));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, (CultureInfo)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, (KeyNameProfile)null!));
	}
}
