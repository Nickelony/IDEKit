using System.Globalization;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers the words of a language in the WPF gesture formatter, whose converters return the same text for every culture.
/// </summary>
[STATestClass]
public sealed class KeyGestureDisplayTextFormatterNamesTests
{
	private static readonly KeyGestureDisplayTextFormatter s_german = new KeyGestureDisplayTextFormatter().WithNames(
		KeyNameProfile.ForCulture(new CultureInfo("de-DE"))
	);

	private static readonly KeyGestureDisplayTextFormatter s_french = new KeyGestureDisplayTextFormatter().WithNames(
		KeyNameProfile.ForCulture(new CultureInfo("fr-FR"))
	);

	private static readonly KeyGestureDisplayTextFormatter s_unlisted = new KeyGestureDisplayTextFormatter().WithNames(
		KeyNameProfile.ForCulture(new CultureInfo("ja-JP"))
	);

	private static string Render(KeyGestureDisplayTextFormatter formatter, KeyCode key, KeyModifiers modifiers) =>
		formatter.GetDisplayText(new KeyStroke(key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.S, KeyModifiers.Control, "Strg+S")]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Strg+Umschalt+Entf")]
	[DataRow(KeyCode.Insert, KeyModifiers.Alt, "Alt+Einfg")]
	[DataRow(KeyCode.Delete, KeyModifiers.None, "Entf")]
	[DataRow(KeyCode.Home, KeyModifiers.Control, "Strg+Pos1")]
	[DataRow(KeyCode.PageUp, KeyModifiers.None, "Bild auf")]
	[DataRow(KeyCode.S, KeyModifiers.Meta | KeyModifiers.Shift, "Windows+Umschalt+S")]
	[DataRow(KeyCode.S, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta | KeyModifiers.Shift, "Strg+Alt+Windows+Umschalt+S")]
	public void GetDisplayText_German_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(s_german, key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Maj+Suppr")]
	[DataRow(KeyCode.Enter, KeyModifiers.Alt, "Alt+Entrée")]
	public void GetDisplayText_French_WritesTheWordsOfTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(s_french, key, modifiers));

	/// <summary>
	/// A key or a modifier that the language does not name keeps WPF's text, and so does a culture the package has no
	/// names for.
	/// </summary>
	[TestMethod]
	public void GetDisplayText_TheModifiersOfANamelessLanguage_FollowTheOrderOfWpf()
	{
		Assert.AreEqual("Windows+Shift+S", Render(s_unlisted, KeyCode.S, KeyModifiers.Meta | KeyModifiers.Shift));
		Assert.AreEqual("Ctrl+Alt+Windows+Shift+S", Render(s_unlisted, KeyCode.S, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta | KeyModifiers.Shift));
	}

	[TestMethod]
	public void GetDisplayText_WhatTheLanguageDoesNotName_KeepsTheTextOfWpf()
	{
		Assert.AreEqual("Windows+S", Render(s_german, KeyCode.S, KeyModifiers.Meta));
		Assert.AreEqual("Alt+F4", Render(s_german, KeyCode.F4, KeyModifiers.Alt));
		Assert.AreEqual("Strg+Left", Render(s_german, KeyCode.Left, KeyModifiers.Control));
		Assert.AreEqual("Ctrl+Shift+Delete", Render(s_unlisted, KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift));
		Assert.AreEqual("Ctrl+OemQuestion", Render(s_unlisted, KeyCode.Slash, KeyModifiers.Control));
	}

	[TestMethod]
	[DataRow(KeyCode.S, KeyModifiers.Shift, "Umschalt+S")]
	[DataRow(KeyCode.D5, KeyModifiers.Shift, "Umschalt+5")]
	public void GetDisplayText_AStrokeWpfRejectsAsAGesture_WritesTheModifierInTheLanguage(KeyCode key, KeyModifiers modifiers, string expected) =>
		Assert.AreEqual(expected, Render(s_german, key, modifiers));

	[TestMethod]
	public void GetDisplayText_APunctuationKeyWithALabel_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual("Strg+#", s_german.GetDisplayText(new KeyStroke(KeyCode.Slash, KeyModifiers.Control), TestKeyLayouts.German));

	[TestMethod]
	public void GetDisplayText_AGesture_WritesTheModifierInTheLanguage() =>
		Assert.AreEqual("Strg+Click", Render(s_german, KeyCode.MouseLeft, KeyModifiers.Control));

	[TestMethod]
	public void GetDisplayText_AStrokeByPosition_ResolvesItAndWritesItInTheLanguage()
	{
		var stroke = new KeyStroke(KeyCode.Delete, KeyModifiers.Control);

		Assert.AreEqual("Strg+Entf", s_german.GetDisplayText(stroke, TestKeyLayouts.German));
	}

	[TestMethod]
	public void GetDisplayText_Chord_JoinsTheStrokesInTheLanguage()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.Delete, KeyModifiers.Control));

		Assert.AreEqual("Strg+K, Strg+Entf", s_german.GetDisplayText(chord));
	}

	[TestMethod]
	public void GetDisplayText_NamesOfAHost_ReplaceTheWordsOfWpf()
	{
		var names = new KeyNameProfile(
			new Dictionary<KeyModifiers, string> { [KeyModifiers.Control] = "Ctl" },
			new Dictionary<KeyCode, string> { [KeyCode.Left] = "Pfeil links" }
		);

		KeyGestureDisplayTextFormatter formatter = new KeyGestureDisplayTextFormatter().WithNames(names);

		Assert.AreEqual("Ctl+Pfeil links", Render(formatter, KeyCode.Left, KeyModifiers.Control));
		Assert.AreEqual("Ctl+Shift+S", Render(formatter, KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift));
	}

	/// <summary>
	/// The formatting culture is no interface language: a German regional format under an English interface leaves
	/// the text of WPF, for a formatter that is given no names.
	/// </summary>
	[TestMethod]
	[DoNotParallelize]
	public void CurrentCulture_AGermanFormattingCultureUnderAnEnglishInterface_WritesWpfText()
	{
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo originalUi = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			CultureInfo.CurrentUICulture = new CultureInfo("en-US");

			var stroke = new KeyStroke(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift);

			Assert.AreEqual("Ctrl+Shift+Delete", KeyGestureDisplayTextFormatter.CurrentCulture.GetDisplayText(stroke));
			Assert.AreEqual("Ctrl+Shift+Delete", new KeyGestureDisplayTextFormatter().GetDisplayText(stroke));
			Assert.AreEqual("Ctrl+Shift+Delete", new KeyGestureDisplayTextFormatter(new CultureInfo("de-DE")).GetDisplayText(stroke));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
			CultureInfo.CurrentUICulture = originalUi;
		}
	}

	/// <summary>A formatter given names keeps them whatever the thread's cultures say.</summary>
	[TestMethod]
	[DoNotParallelize]
	public void GetDisplayText_NamesGiven_IgnoreEveryCultureOfTheThread()
	{
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo originalUi = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
			CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");

			Assert.AreEqual("Strg+Entf", Render(s_german, KeyCode.Delete, KeyModifiers.Control));
			Assert.AreEqual("Ctrl+Delete", Render(s_unlisted, KeyCode.Delete, KeyModifiers.Control));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
			CultureInfo.CurrentUICulture = originalUi;
		}
	}

	[TestMethod]
	public void GetDisplayText_TheTypedWordsOfALanguage_ReadBackThroughTheNamesOverloads()
	{
		var chord = new KeyChord(
			new KeyStroke(KeyCode.K, KeyModifiers.Control | KeyModifiers.Shift),
			new KeyStroke(KeyCode.Delete, KeyModifiers.Control)
		);

		foreach (KeyGestureDisplayTextFormatter formatter in new[] { s_german, s_french })
		{
			string text = formatter.GetDisplayText(chord);

			Assert.IsTrue(KeyChord.TryParse(text, formatter.Names, out KeyChord readBack), $"'{text}' does not parse.");
			Assert.AreEqual(chord, readBack, $"'{text}'");
		}
	}

	[TestMethod]
	public void Names_AreTheProfileOfWithNamesAndNeutralBefore()
	{
		Assert.AreSame(KeyNameProfile.Neutral, new KeyGestureDisplayTextFormatter().Names);
		Assert.AreSame(KeyNameProfile.Neutral, KeyGestureDisplayTextFormatter.CurrentCulture.Names);
		Assert.AreEqual(KeyNameProfile.ForCulture(new CultureInfo("de-DE")), s_german.Names);
	}

	[TestMethod]
	public void WithNames_NullNames_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => s_german.WithNames(null!));

	[TestMethod]
	public void WithNames_ReplacesTheNamesAndLeavesTheFormatterItWasCalledOnAlone()
	{
		KeyGestureDisplayTextFormatter named = s_german.WithNames(KeyNameProfile.Neutral);

		Assert.AreEqual("Ctrl+Delete", Render(named, KeyCode.Delete, KeyModifiers.Control));
		Assert.AreEqual("Strg+Entf", Render(s_german, KeyCode.Delete, KeyModifiers.Control));
	}
}
