using System.Globalization;
using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Covers the words of a language in the WPF gesture formatter, whose converters return the same text for every culture.
/// </summary>
[STATestClass]
public sealed class KeyGestureDisplayTextFormatterNamesTests
{
	private static readonly KeyGestureDisplayTextFormatter s_german = new(new CultureInfo("de-DE"));
	private static readonly KeyGestureDisplayTextFormatter s_french = new(new CultureInfo("fr-FR"));
	private static readonly KeyGestureDisplayTextFormatter s_unlisted = new(new CultureInfo("ja-JP"));

	private static string Render(KeyGestureDisplayTextFormatter formatter, KeyCode key, KeyModifiers modifiers) =>
		formatter.GetDisplayText(new KeyStroke(key, modifiers));

	[TestMethod]
	[DataRow(KeyCode.S, KeyModifiers.Control, "Strg+S")]
	[DataRow(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift, "Strg+Umschalt+Entf")]
	[DataRow(KeyCode.Insert, KeyModifiers.Alt, "Alt+Einfg")]
	[DataRow(KeyCode.Delete, KeyModifiers.None, "Entf")]
	[DataRow(KeyCode.Home, KeyModifiers.Control, "Strg+Pos1")]
	[DataRow(KeyCode.PageUp, KeyModifiers.None, "Bild auf")]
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
	/// The formatter given names plays no part of the culture, so a German current culture leaves the text
	/// of the names.
	/// </summary>
	[TestMethod]
	[DoNotParallelize]
	public void GetDisplayText_NamesGiven_IgnoreTheCurrentCulture()
	{
		CultureInfo original = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("de-DE");

			Assert.AreEqual("Ctrl+S", new KeyGestureDisplayTextFormatter().WithNames(KeyNameProfile.Neutral).GetDisplayText(new KeyStroke(KeyCode.S, KeyModifiers.Control)));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	/// <summary>The formatter without a fixed culture follows the current culture at each call.</summary>
	[TestMethod]
	[DoNotParallelize]
	public void CurrentCulture_FollowsTheCultureOfEachCall()
	{
		CultureInfo original = CultureInfo.CurrentCulture;

		try
		{
			var stroke = new KeyStroke(KeyCode.Delete, KeyModifiers.Control);

			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			Assert.AreEqual("Strg+Entf", KeyGestureDisplayTextFormatter.CurrentCulture.GetDisplayText(stroke));

			CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
			Assert.AreEqual("Ctrl+Suppr", KeyGestureDisplayTextFormatter.CurrentCulture.GetDisplayText(stroke));

			CultureInfo.CurrentCulture = new CultureInfo("en-US");
			Assert.AreEqual("Ctrl+Delete", KeyGestureDisplayTextFormatter.CurrentCulture.GetDisplayText(stroke));
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	[TestMethod]
	public void GetDisplayText_TheTextOfALanguage_ReadsBackThroughTheCultureOverloads()
	{
		var chord = new KeyChord(
			new KeyStroke(KeyCode.K, KeyModifiers.Control | KeyModifiers.Shift),
			new KeyStroke(KeyCode.Delete, KeyModifiers.Control)
		);

		foreach ((KeyGestureDisplayTextFormatter formatter, string culture) in new[] { (s_german, "de-DE"), (s_french, "fr-FR") })
		{
			string text = formatter.GetDisplayText(chord);

			Assert.IsTrue(KeyChord.TryParse(text, new CultureInfo(culture), out KeyChord readBack), $"{culture}: '{text}' does not parse.");
			Assert.AreEqual(chord, readBack, $"{culture}: '{text}'");
		}
	}

	[TestMethod]
	public void WithNames_NullNames_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => s_german.WithNames(null!));

	[TestMethod]
	public void WithNames_ReplacesTheNamesOfTheCultureAndLeavesTheFormatterItWasCalledOnAlone()
	{
		KeyGestureDisplayTextFormatter named = s_german.WithNames(KeyNameProfile.Neutral);

		Assert.AreEqual("Ctrl+Delete", Render(named, KeyCode.Delete, KeyModifiers.Control));
		Assert.AreEqual("Strg+Entf", Render(s_german, KeyCode.Delete, KeyModifiers.Control));
	}
}
