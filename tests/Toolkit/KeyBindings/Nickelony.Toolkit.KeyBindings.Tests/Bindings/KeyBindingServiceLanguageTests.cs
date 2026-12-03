using System.Globalization;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers a change of the language of the display text: the shortcut text follows the formatter, and the saved
/// overrides stay in the canonical names.
/// </summary>
[TestClass]
public sealed class KeyBindingServiceLanguageTests
{
	private static readonly KeyStroke s_controlShiftDelete = new(KeyCode.Delete, KeyModifiers.Control | KeyModifiers.Shift);

	private static IKeyDisplayTextFormatter FormatterFor(string culture) =>
		new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows with { Names = KeyNameProfile.ForCulture(new CultureInfo(culture)) });

	[TestMethod]
	public async Task Apply_UnderAGermanFormatter_ShowsGermanTextAndSavesCanonicalNames()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(
			saveOverrides: snapshot =>
			{
				saved = snapshot;
				return true;
			},
			displayTextFormatter: FormatterFor("de-DE")
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [s_controlShiftDelete]));

		Assert.AreEqual("Strg+Umschalt+Entf", service.GetShortcutText(TestCommand.Save));
		Assert.IsNotNull(saved);
		Assert.AreEqual("Delete", saved.Entries[0].Bindings[0].Strokes[0].KeyName);
		Assert.AreEqual((int)(KeyModifiers.Control | KeyModifiers.Shift), saved.Entries[0].Bindings[0].Strokes[0].Modifiers);
	}

	[TestMethod]
	public async Task Apply_UnderEachLanguage_SavesTheSameDocument()
	{
		var documents = new List<KeyBindingOverrides>();

		foreach (string culture in new[] { "de-DE", "fr-FR", "pl-PL", "en-US" })
		{
			KeyBindingService service = CreateService(
				saveOverrides: snapshot =>
				{
					documents.Add(snapshot);
					return true;
				},
				displayTextFormatter: FormatterFor(culture)
			);

			await service.ApplyAsync(TestCommand.Save, [s_controlShiftDelete]);
		}

		Assert.HasCount(4, documents);

		foreach (KeyBindingOverrides document in documents)
		{
			Assert.AreEqual(documents[0].Version, document.Version);
			Assert.AreEqual(documents[0].Entries[0].CommandId, document.Entries[0].CommandId);
			Assert.AreEqual(documents[0].Entries[0].Bindings[0].Strokes[0].KeyName, document.Entries[0].Bindings[0].Strokes[0].KeyName);
			Assert.AreEqual(documents[0].Entries[0].Bindings[0].Strokes[0].Modifiers, document.Entries[0].Bindings[0].Strokes[0].Modifiers);
		}
	}

	[TestMethod]
	public async Task Create_ALanguageChangeOverTheSavedOverrides_KeepsTheBindingAndTranslatesTheText()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService german = CreateService(
			saveOverrides: snapshot =>
			{
				saved = snapshot;
				return true;
			},
			displayTextFormatter: FormatterFor("de-DE")
		);

		await german.ApplyAsync(TestCommand.Save, [s_controlShiftDelete]);

		Assert.IsNotNull(saved);

		KeyBindingService french = CreateService(saved, displayTextFormatter: FormatterFor("fr-FR"));
		KeyBindingService unlisted = CreateService(saved, displayTextFormatter: FormatterFor("ja-JP"));

		Assert.AreEqual(s_controlShiftDelete, french.GetBindings(TestCommand.Save)[0]);
		Assert.AreEqual("Ctrl+Maj+Suppr", french.GetShortcutText(TestCommand.Save));
		Assert.AreEqual("Ctrl+Shift+Delete", unlisted.GetShortcutText(TestCommand.Save));
	}

	[TestMethod]
	public void ToString_OfAStrokeAndAChord_StaysCanonical()
	{
		Assert.AreEqual("Control+Shift+Delete", s_controlShiftDelete.ToString());
		Assert.AreEqual("Control+K, Control+Shift+Delete", new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), s_controlShiftDelete).ToString());
	}
}
