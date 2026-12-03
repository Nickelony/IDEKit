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

	private static DesktopKeyDisplayTextFormatter FormatterFor(KeyDisplayProfile profile, CultureInfo culture) =>
		new(profile with { Names = KeyNameProfile.ForCulture(culture) });

	[TestMethod]
	[DataRow(KeyCode.S, KeyModifiers.Control, "Strg+S")]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Strg+Umschalt+Entf")]
	[DataRow(KeyCode.Insert, KeyModifiers.Shift, "Umschalt+Einfg")]
	[DataRow(KeyCode.Home, KeyModifiers.None, "Pos1")]
	[DataRow(KeyCode.PageUp, KeyModifiers.Alt, "Alt+Bild auf")]
	[DataRow(KeyCode.Backspace, KeyModifiers.None, "Rücktaste")]
	[DataRow(KeyCode.Enter, KeyModifiers.Control, "Strg+Eingabe")]
	public void GetDisplayText_German_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(FormatterFor(KeyDisplayProfile.Windows, s_german), key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Maj+Suppr")]
	[DataRow(KeyCode.Enter, KeyModifiers.Alt, "Alt+Entrée")]
	[DataRow(KeyCode.Space, KeyModifiers.Control, "Ctrl+Espace")]
	[DataRow(KeyCode.End, KeyModifiers.None, "Fin")]
	public void GetDisplayText_French_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(FormatterFor(KeyDisplayProfile.Windows, s_french), key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.Space, KeyModifiers.Control, "Ctrl+Spacja")]
	[DataRow(KeyCode.PageDown, KeyModifiers.Control, "Ctrl+Page Down")]
	[DataRow(KeyCode.Delete, KeyModifiers.None, "Delete")]
	public void GetDisplayText_Polish_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(FormatterFor(KeyDisplayProfile.Windows, s_polish), key, modifiers));

	[TestMethod]
	[DataRow("es-ES", KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Mayús+Supr")]
	[DataRow("es-ES", KeyCode.PageDown, KeyModifiers.None, "Av Pág")]
	[DataRow("it-IT", KeyCode.Delete, KeyModifiers.Shift, "Maiusc+Canc")]
	[DataRow("it-IT", KeyCode.Enter, KeyModifiers.None, "Invio")]
	public void GetDisplayText_SpanishAndItalian_WriteTheWordsOfTheLanguage(string culture, KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(FormatterFor(KeyDisplayProfile.Windows, new CultureInfo(culture)), key, modifiers));

	[TestMethod]
	public void GetDisplayText_AKeyOrModifierTheLanguageDoesNotName_KeepsTheTextOfTheProfile()
	{
		var formatter = FormatterFor(KeyDisplayProfile.Windows, s_german);

		Assert.AreEqual("Win+S", Render(formatter, KeyCode.S, KeyModifiers.Meta));
		Assert.AreEqual("Esc", Render(formatter, KeyCode.Escape, KeyModifiers.None));
		Assert.AreEqual("Num 5", Render(formatter, KeyCode.NumPad5, KeyModifiers.None));
		Assert.AreEqual("F9", Render(formatter, KeyCode.F9, KeyModifiers.None));
		Assert.AreEqual("Double Ctrl", Render(formatter, KeyCode.ControlDoubleTap, KeyModifiers.None), "A gesture word is the profile's.");
	}

	/// <summary>
	/// The names replace the neutral English words of the macOS preset too, and its glyphs and its own words stay.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_MacOsProfile_KeepsItsGlyphsAndWordsAndNamesTheNeutralWords()
	{
		DesktopKeyDisplayTextFormatter formatter = FormatterFor(KeyDisplayProfile.MacOS, s_german);

		Assert.AreEqual("⌃⇧S", Render(formatter, KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("⌘Pos1", Render(formatter, KeyCode.Home, KeyModifiers.Meta), "A key the profile does not spell takes the name.");
		Assert.AreEqual("⌃Entf", Render(formatter, KeyCode.Delete, KeyModifiers.Control), "Forward Delete is a neutral word.");
		Assert.AreEqual("Eingabe", Render(formatter, KeyCode.Enter, KeyModifiers.None), "Return is a neutral word.");
		Assert.AreEqual("Bild auf", Render(formatter, KeyCode.PageUp, KeyModifiers.None), "Page Up is the member name with a space.");
		Assert.AreEqual("Delete", Render(formatter, KeyCode.Backspace, KeyModifiers.None), "A word of the profile that is no neutral word of the key stays.");
		Assert.AreEqual("←", Render(formatter, KeyCode.Left, KeyModifiers.None), "A glyph stays.");
	}

	[TestMethod]
	public void GetDisplayText_DefaultProfile_WritesTheNamesOverTheCanonicalWords()
	{
		var formatter = FormatterFor(KeyDisplayProfile.Default, s_german);

		Assert.AreEqual("Strg+Umschalt+Entf", Render(formatter, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Meta+Pos1", Render(formatter, KeyCode.Home, KeyModifiers.Meta));
	}

	[TestMethod]
	public void GetDisplayText_LabelOverridesOfTheProfile_WinOverTheNames()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			GetKeyLabelOverride = key => key == KeyCode.Delete ? "Del" : null,
			GetModifierLabelOverride = modifier => modifier == KeyModifiers.Control ? "Ctl" : null,
		};

		var formatter = new DesktopKeyDisplayTextFormatter(profile with { Names = KeyNameProfile.ForCulture(s_german) });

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

		var formatter = new DesktopKeyDisplayTextFormatter(profile with { Names = KeyNameProfile.ForCulture(s_german) });

		Assert.AreEqual("Ctl+Umschalt+Rem", Render(formatter, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Ctl+Einfg", Render(formatter, KeyCode.Insert, KeyModifiers.Control));
	}

	[TestMethod]
	public void GetDisplayText_AGesture_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual(
			"Strg+Click",
			Render(FormatterFor(KeyDisplayProfile.Windows, s_german), KeyCode.MouseLeft, KeyModifiers.Control)
		);

	[TestMethod]
	public void GetDisplayText_AStrokeByPositionWithoutALayout_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual(
			"Strg+[W]",
			FormatterFor(KeyDisplayProfile.Windows, s_german).GetDisplayText(
				new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position)
			)
		);

	[TestMethod]
	public void GetDisplayText_Chord_JoinsTheStrokesInTheLanguage()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.Delete, KeyModifiers.Control));

		Assert.AreEqual("Strg+K, Strg+Entf", FormatterFor(KeyDisplayProfile.Windows, s_german).GetDisplayText(chord));
	}

	/// <summary>An unlisted culture, and a formatter given no culture, write the words of the profile for every key.</summary>
	[TestMethod]
	[DataRow("en-US")]
	[DataRow("ja-JP")]
	[DataRow("")]
	public void GetDisplayText_AnUnlistedCulture_WritesTheTextOfTheProfileForEveryKey(string culture)
	{
		var formatter = FormatterFor(KeyDisplayProfile.Windows, new CultureInfo(culture));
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

		var formatter = new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows with { Names = names });

		Assert.AreEqual("Ctl+Pfeil links", Render(formatter, KeyCode.Left, KeyModifiers.Control));
		Assert.AreEqual("Shift+Right", Render(formatter, KeyCode.Right, KeyModifiers.Shift));
	}

	[TestMethod]
	public void Constructor_NullProfile_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new DesktopKeyDisplayTextFormatter(null!));

	[TestMethod]
	public void GetDisplayText_AProfileTextThatIsANeutralWord_GivesWayToTheName()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			KeyTextOverrides = new Dictionary<KeyCode, string>
			{
				[KeyCode.Delete] = "Del",
				[KeyCode.Insert] = "Ins.",
				[KeyCode.Home] = "Start",
			},
			Names = KeyNameProfile.ForCulture(s_german),
		};

		var formatter = new DesktopKeyDisplayTextFormatter(profile);

		Assert.AreEqual("Entf", Render(formatter, KeyCode.Delete, KeyModifiers.None), "Del is a neutral word.");
		Assert.AreEqual("Ins.", Render(formatter, KeyCode.Insert, KeyModifiers.None), "A word the host chose stays.");
		Assert.AreEqual("Start", Render(formatter, KeyCode.Home, KeyModifiers.None), "A word the host chose stays.");
	}

	[TestMethod]
	public void GetDisplayText_DefaultProfileUnderALanguageWithNoControlName_KeepsTheCanonicalControl()
	{
		DesktopKeyDisplayTextFormatter polish = FormatterFor(KeyDisplayProfile.Default, new CultureInfo("pl-PL"));
		DesktopKeyDisplayTextFormatter french = FormatterFor(KeyDisplayProfile.Default, new CultureInfo("fr-FR"));
		DesktopKeyDisplayTextFormatter english = FormatterFor(KeyDisplayProfile.Default, new CultureInfo("en-US"));

		Assert.AreEqual("Control+S", Render(english, KeyCode.S, KeyModifiers.Control));
		Assert.AreEqual("Control+S", Render(polish, KeyCode.S, KeyModifiers.Control));
		Assert.AreEqual("Control+Maj+S", Render(french, KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift));
	}

	/// <summary>The profile answers what its formatter writes, so a legend built from it agrees with the shortcut text.</summary>
	[TestMethod]
	public void GetModifierLabel_ANamedModifier_IsTheTextTheFormatterWrites()
	{
		KeyDisplayProfile german = KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(s_german) };

		Assert.AreEqual("Strg", german.GetModifierLabel(KeyModifiers.Control));
		Assert.AreEqual("Umschalt", german.GetModifierLabel(KeyModifiers.Shift));
		Assert.AreEqual("Win", german.GetModifierLabel(KeyModifiers.Meta), "A modifier the language does not name keeps the label.");
		Assert.AreEqual("Ctrl", KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Control));

		var formatter = new DesktopKeyDisplayTextFormatter(german);

		Assert.AreEqual($"{german.GetModifierLabel(KeyModifiers.Control)}+S", Render(formatter, KeyCode.S, KeyModifiers.Control));
	}

	[TestMethod]
	public void GetModifierLabel_MacOsWithNames_KeepsTheGlyphAndAnOverrideWins()
	{
		KeyDisplayProfile mac = KeyDisplayProfile.MacOS with { Names = KeyNameProfile.ForCulture(s_german) };

		Assert.AreEqual("⌃", mac.GetModifierLabel(KeyModifiers.Control));
		Assert.AreEqual("⇧", mac.GetModifierLabel(KeyModifiers.Shift));
		Assert.AreEqual("Ctl", (mac with { GetModifierLabelOverride = modifier => modifier == KeyModifiers.Control ? "Ctl" : null }).GetModifierLabel(KeyModifiers.Control));
	}

	[TestMethod]
	public void ToString_OfProfilesThatDifferOnlyInTheirNames_DiffersToo() =>
		Assert.AreNotEqual(KeyDisplayProfile.Windows.ToString(), (KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(s_german) }).ToString());

	[TestMethod]
	public void Profile_Names_DefaultToNeutralAndRefuseNull()
	{
		Assert.AreSame(KeyNameProfile.Neutral, KeyDisplayProfile.Windows.Names);
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Windows with { Names = null! });
	}

	[TestMethod]
	public void Profile_Equality_ComparesTheNamesByValue()
	{
		KeyDisplayProfile first = KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(s_german) };
		KeyDisplayProfile second = KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(s_german) };

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
		Assert.AreNotEqual(KeyDisplayProfile.Windows, first);
		Assert.AreNotEqual(first, KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(s_french) });
	}
}
