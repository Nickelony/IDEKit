namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Verifies the parser of typed and rendered key text: that every stroke a preset renders
/// reads back through that preset, that the canonical grammar stays the one <see cref="KeyStroke.TryParse"/> reads,
/// and that a host's aliases and localized labels are read.
/// </summary>
[TestClass]
public sealed class KeyTextParserTests
{
	private static readonly KeyModifiers[] s_modifierSets =
	[
		.. Enumerable
			.Range(0, 16)
			.Select(bits =>
				(KeyModifiers)(
					((bits & 1) != 0 ? KeyModifiers.Control : KeyModifiers.None)
					| ((bits & 2) != 0 ? KeyModifiers.Shift : KeyModifiers.None)
					| ((bits & 4) != 0 ? KeyModifiers.Alt : KeyModifiers.None)
					| ((bits & 8) != 0 ? KeyModifiers.Meta : KeyModifiers.None)
				)
			),
	];

	public static IEnumerable<object[]> Presets =>
		[
			["Default", KeyDisplayProfile.Default],
			["Windows", KeyDisplayProfile.Windows],
			["Linux", KeyDisplayProfile.Linux],
			["MacOS", KeyDisplayProfile.MacOS],
		];

	[TestMethod]
	[DynamicData(nameof(Presets))]
	public void EveryStrokeAPresetRenders_ReadsBackThroughThatPreset(string name, KeyDisplayProfile profile)
	{
		var formatter = new DesktopKeyDisplayTextFormatter(profile);
		KeyTextParser parser = profile.CreateParser();

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			foreach (KeyModifiers modifiers in s_modifierSets)
			{
				if (!KeyStroke.TryCreate(key, modifiers, out KeyStroke stroke))
					continue;

				string text = formatter.GetDisplayText(stroke);

				Assert.IsTrue(parser.TryParseStroke(text, out KeyStroke readBack), $"{name}: '{text}' does not parse.");
				Assert.AreEqual(stroke, readBack, $"{name}: '{text}' reads as {readBack}.");
			}
		}
	}

	[TestMethod]
	[DynamicData(nameof(Presets))]
	public void EveryChordAPresetRenders_ReadsBackThroughThatPreset(string name, KeyDisplayProfile profile)
	{
		var formatter = new DesktopKeyDisplayTextFormatter(profile);
		KeyTextParser parser = profile.CreateParser();

		// The keys whose labels hold a space, a separator or a glyph are the ones a chord could mis-split.
		KeyCode[] tricky =
		[
			KeyCode.NumPad0,
			KeyCode.Add,
			KeyCode.PageUp,
			KeyCode.Delete,
			KeyCode.Backspace,
			KeyCode.Left,
			KeyCode.Comma,
			KeyCode.Escape,
		];

		// A gesture is a chord of one stroke, so only the keys are paired.
		KeyCode[] keys = [.. Enum.GetValues<KeyCode>().Where(key => !new KeyStroke(key, KeyModifiers.None).IsGesture)];

		foreach (KeyCode first in keys)
		{
			foreach (KeyCode second in tricky)
			{
				AssertChordReadsBack(
					name,
					formatter,
					parser,
					first: new KeyStroke(first, KeyModifiers.Control),
					second: new KeyStroke(second, KeyModifiers.None)
				);
			}
		}

		foreach (KeyCode first in tricky)
		{
			foreach (KeyCode second in keys)
			{
				AssertChordReadsBack(
					name,
					formatter,
					parser,
					first: new KeyStroke(first, KeyModifiers.Shift | KeyModifiers.Meta),
					second: new KeyStroke(second, KeyModifiers.Alt)
				);
			}
		}
	}

	private static void AssertChordReadsBack(
		string name,
		DesktopKeyDisplayTextFormatter formatter,
		KeyTextParser parser,
		KeyStroke first,
		KeyStroke second
	)
	{
		var chord = new KeyChord(first, second);
		string text = formatter.GetDisplayText(chord);

		Assert.IsTrue(parser.TryParseChord(text, out KeyChord readBack), $"{name}: '{text}' does not parse.");
		Assert.AreEqual(chord, readBack, $"{name}: '{text}' reads as {readBack}.");
	}

	[TestMethod]
	[DataRow("NumPad 0", KeyCode.NumPad0)]
	[DataRow("numpad 9", KeyCode.NumPad9)]
	[DataRow("NumPad0", KeyCode.NumPad0)]
	[DataRow("NumPad +", KeyCode.Add)]
	public void TheDefaultProfile_ReadsTheKeypadText(string text, KeyCode expected)
	{
		Assert.IsTrue(KeyDisplayProfile.Default.CreateParser().TryParseStroke(text, out KeyStroke stroke));
		Assert.AreEqual(expected, stroke.Key);
	}

	[TestMethod]
	public void TheMacOSProfile_ReadsGlyphModifiersWithoutASeparator()
	{
		KeyTextParser parser = KeyDisplayProfile.MacOS.CreateParser();

		Assert.IsTrue(parser.TryParseStroke("⇧⌘Z", out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Z, KeyModifiers.Shift | KeyModifiers.Meta), stroke);

		Assert.IsTrue(parser.TryParseStroke("⌃⌥⇧⌘Forward Delete", out KeyStroke all));
		Assert.AreEqual(new KeyStroke(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta), all);

		Assert.IsTrue(parser.TryParseChord("⌘K ⌘S", out KeyChord chord));
		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Meta), new KeyStroke(KeyCode.S, KeyModifiers.Meta)), chord);
	}

	[TestMethod]
	public void AProfileLabel_WinsOverTheCanonicalNameOfAnotherKey()
	{
		Assert.IsTrue(KeyDisplayProfile.MacOS.CreateParser().TryParseStroke("Delete", out KeyStroke macDelete));
		Assert.AreEqual(KeyCode.Backspace, macDelete.Key);

		Assert.IsTrue(KeyDisplayProfile.Windows.CreateParser().TryParseStroke("Delete", out KeyStroke windowsDelete));
		Assert.AreEqual(KeyCode.Delete, windowsDelete.Key);

		Assert.IsTrue(KeyDisplayProfile.MacOS.CreateParser().TryParseStroke("Backspace", out KeyStroke canonical));
		Assert.AreEqual(KeyCode.Backspace, canonical.Key);
	}

	[TestMethod]
	[DataRow("Ctrl+S", KeyCode.S, KeyModifiers.Control)]
	[DataRow("ctrl + shift + s", KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow("Cmd+Enter", KeyCode.Enter, KeyModifiers.Meta)]
	[DataRow("Win+Left", KeyCode.Left, KeyModifiers.Meta)]
	[DataRow("Windows+Left", KeyCode.Left, KeyModifiers.Meta)]
	[DataRow("Super+Up", KeyCode.Up, KeyModifiers.Meta)]
	[DataRow("Ctrl+Ctrl+5", KeyCode.D5, KeyModifiers.Control)]
	public void Canonical_ReadsTheAliasesOfTheStrokeGrammar(string text, KeyCode key, KeyModifiers modifiers)
	{
		Assert.IsTrue(KeyTextParser.Canonical.TryParseStroke(text, out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(key, modifiers), stroke);
	}

	[TestMethod]
	[DataRow("Ctrl")]
	[DataRow("Ctrl+")]
	[DataRow("+K")]
	[DataRow("Ctrl++K")]
	[DataRow("K+Ctrl")]
	[DataRow("Ctrl+K+S")]
	[DataRow("Ctrl+K Ctrl+S")]
	[DataRow("62")]
	[DataRow("NotAKey")]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow(null)]
	public void Canonical_RejectsWhatTheStrokeGrammarRejects(string? text)
	{
		Assert.IsFalse(KeyTextParser.Canonical.TryParseStroke(text, out KeyStroke stroke));
		Assert.AreEqual(default, stroke);
	}

	[TestMethod]
	public void Canonical_ReadsChordsSeparatedBySpacesTabsAndCommas_AndCapsTheirLength()
	{
		Assert.IsTrue(KeyTextParser.Canonical.TryParseChord("ctrl+k,\tctrl+s  A,, B ,", out KeyChord chord));
		Assert.AreEqual(4, chord.StrokeCount);

		Assert.IsTrue(KeyTextParser.Canonical.TryParseChord(string.Join(' ', Enumerable.Repeat("A", KeyChord.MaxStrokes)), out _));

		Assert.IsFalse(
			KeyTextParser.Canonical.TryParseChord(string.Join(' ', Enumerable.Repeat("A", KeyChord.MaxStrokes + 1)), out KeyChord tooLong)
		);

		Assert.IsFalse(tooLong.IsInitialized);
	}

	[TestMethod]
	public void ModifierAliases_CanBeAddedAndRemoved_WithoutChangingTheOriginalParser()
	{
		KeyTextParser option = KeyTextParser.Canonical.WithModifierAlias("option", KeyModifiers.Alt);
		KeyTextParser noWin = KeyTextParser.Canonical.WithoutModifierAlias("win");

		Assert.IsTrue(option.TryParseStroke("Option+S", out KeyStroke added));
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Alt), added);
		Assert.IsFalse(KeyTextParser.Canonical.TryParseStroke("Option+S", out _));

		Assert.IsFalse(noWin.TryParseStroke("Win+S", out _));
		Assert.IsTrue(noWin.TryParseStroke("Cmd+S", out _));
		Assert.IsTrue(KeyTextParser.Canonical.TryParseStroke("Win+S", out _));

		Assert.AreSame(KeyTextParser.Canonical, KeyTextParser.Canonical.WithoutModifierAlias("never-an-alias"));
	}

	[TestMethod]
	public void KeyAliases_CanBeAddedAndRemoved()
	{
		KeyTextParser del = KeyTextParser.Canonical.WithKeyAlias("Del", KeyCode.Delete).WithKeyAlias("Return", KeyCode.Enter);

		Assert.IsTrue(del.TryParseStroke("Ctrl+Del", out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Delete, KeyModifiers.Control), stroke);
		Assert.IsTrue(del.TryParseStroke("return", out KeyStroke enter));
		Assert.AreEqual(KeyCode.Enter, enter.Key);

		KeyTextParser noEscape = KeyTextParser.Canonical.WithoutKeyAlias("Escape");

		Assert.IsFalse(noEscape.TryParseStroke("Escape", out _));
		Assert.AreSame(KeyTextParser.Canonical, KeyTextParser.Canonical.WithoutKeyAlias("never-an-alias"));
	}

	[TestMethod]
	public void TheAliasMethods_RejectABlankAliasAndAnUndefinedValue()
	{
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithModifierAlias(" ", KeyModifiers.Alt));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyTextParser.Canonical.WithModifierAlias(null!, KeyModifiers.Alt));
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithModifierAlias("both", KeyModifiers.Alt | KeyModifiers.Shift));
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithModifierAlias("none", KeyModifiers.None));
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithKeyAlias("", KeyCode.A));
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithKeyAlias("x", (KeyCode)(-1)));
		Assert.ThrowsExactly<ArgumentException>(() => KeyTextParser.Canonical.WithoutModifierAlias(""));
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyTextParser.Canonical.WithoutKeyAlias(null!));
	}

	[TestMethod]
	public void GetModifierLabel_ReturnsTheLabelOfEachModifierOfThePreset()
	{
		Assert.AreEqual("Ctrl", KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Control));
		Assert.AreEqual("Win", KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Meta));
		Assert.AreEqual("⌥", KeyDisplayProfile.MacOS.GetModifierLabel(KeyModifiers.Alt));
		Assert.AreEqual(string.Empty, KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Control | KeyModifiers.Shift));
	}

	[TestMethod]
	public void LocalizedLabels_AreRenderedAndReadBack_AndTheDefaultKeepsTheUsLabels()
	{
		Dictionary<KeyCode, string> keys = new() { [KeyCode.Escape] = "Esc.", [KeyCode.Space] = "Leertaste" };
		Dictionary<KeyModifiers, string> modifiers = new() { [KeyModifiers.Control] = "Strg" };

		KeyDisplayProfile german = KeyDisplayProfile.Windows with
		{
			GetKeyLabelOverride = key => keys.GetValueOrDefault(key),
			GetModifierLabelOverride = modifier => modifiers.GetValueOrDefault(modifier),
		};

		var formatter = new DesktopKeyDisplayTextFormatter(german);

		Assert.AreEqual("Strg+Leertaste", formatter.GetDisplayText(new KeyStroke(KeyCode.Space, KeyModifiers.Control)));
		Assert.AreEqual("Shift+Esc.", formatter.GetDisplayText(new KeyStroke(KeyCode.Escape, KeyModifiers.Shift)));

		Assert.AreEqual(
			"Alt+Enter",
			formatter.GetDisplayText(new KeyStroke(KeyCode.Enter, KeyModifiers.Alt)),
			"A key the delegate skips keeps its label."
		);

		Assert.AreEqual(
			"Ctrl+Esc",
			new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows).GetDisplayText(new KeyStroke(KeyCode.Escape, KeyModifiers.Control))
		);

		KeyTextParser parser = german.CreateParser();

		Assert.IsTrue(parser.TryParseStroke("Strg+Leertaste", out KeyStroke stroke));
		Assert.AreEqual(new KeyStroke(KeyCode.Space, KeyModifiers.Control), stroke);
		Assert.IsTrue(parser.TryParseStroke("Ctrl+Space", out KeyStroke canonical), "The canonical names are still read.");
		Assert.AreEqual(stroke, canonical);
	}

	[TestMethod]
	public void LocalizedLabels_FollowTheDelegateAtEachRender_SoALanguageSwitchNeedsNoNewProfile()
	{
		string language = "en";

		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			GetModifierLabelOverride = modifier => modifier == KeyModifiers.Control && language == "de" ? "Strg" : null,
		};

		var formatter = new DesktopKeyDisplayTextFormatter(profile);
		var stroke = new KeyStroke(KeyCode.S, KeyModifiers.Control);

		Assert.AreEqual("Ctrl+S", formatter.GetDisplayText(stroke));

		language = "de";

		Assert.AreEqual("Strg+S", formatter.GetDisplayText(stroke));
	}

	[TestMethod]
	public void TheLabelDelegates_TakePartInEqualityByReference()
	{
		Func<KeyCode, string?> same = _ => null;

		Assert.AreEqual(KeyDisplayProfile.Windows with { GetKeyLabelOverride = same }, KeyDisplayProfile.Windows with { GetKeyLabelOverride = same });
		Assert.AreNotEqual(KeyDisplayProfile.Windows, KeyDisplayProfile.Windows with { GetKeyLabelOverride = same });
		Assert.AreEqual("Ctrl", KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Control));
		Assert.AreEqual(string.Empty, KeyDisplayProfile.Windows.GetModifierLabel(KeyModifiers.Control | KeyModifiers.Shift));
	}

	[TestMethod]
	public void ARepeatedKeyLabel_IsRefusedByNamingBothKeys_BecauseTheTextCouldNotReadBackAsEither()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Default with { NumPadPrefix = string.Empty };

		InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(profile.CreateParser);

		Assert.Contains("'0'", exception.Message);
		Assert.Contains(nameof(KeyCode.D0), exception.Message);
		Assert.Contains(nameof(KeyCode.NumPad0), exception.Message);
	}

	[TestMethod]
	public void ALocalizedLabelThatTwoKeysShare_IsRefusedWithoutRegardToCase()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with
		{
			GetKeyLabelOverride = key =>
				key switch
				{
					KeyCode.PageUp => "Seite",
					KeyCode.PageDown => "seite",
					_ => null,
				},
		};

		InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(profile.CreateParser);

		Assert.Contains(nameof(KeyCode.PageUp), exception.Message);
		Assert.Contains(nameof(KeyCode.PageDown), exception.Message);
	}

	[TestMethod]
	public void ARepeatedModifierLabel_IsRefusedByNamingBothModifiers()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Windows with { MetaLabel = "Ctrl" };

		InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(profile.CreateParser);

		Assert.Contains(nameof(KeyModifiers.Control), exception.Message);
		Assert.Contains(nameof(KeyModifiers.Meta), exception.Message);
	}
}
