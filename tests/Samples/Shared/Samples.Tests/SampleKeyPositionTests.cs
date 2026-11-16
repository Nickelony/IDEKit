using System.IO;
using Nickelony.Toolkit.KeyBindings;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the shortcuts of the sample that name the place of a key, and how the key bindings window picks the stroke
/// of a recorded press.
/// </summary>
[STATestClass]
public sealed class SampleKeyPositionTests
{
	private static KeyChord PositionChord(KeyCode position, KeyModifiers modifiers) =>
		new(new KeyStroke(position, modifiers, KeyStrokeKind.Position));

	[TestMethod]
	public async Task TheNavigationPair_IsBoundByTheBracketPlacesBesideItsArrows()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SampleKeyBindings keys = workbench.Commands.KeyBindings;

				Assert.Contains(PositionChord(KeyCode.LeftBracket, KeyModifiers.Alt), keys.GetBindings(SampleCommandIds.GoBack));
				Assert.Contains(PositionChord(KeyCode.RightBracket, KeyModifiers.Alt), keys.GetBindings(SampleCommandIds.GoForward));

				Assert.IsTrue(keys.IsBoundByPosition(SampleCommandIds.GoBack));
				Assert.IsTrue(keys.IsBoundByPosition(SampleCommandIds.GoForward));
				Assert.IsFalse(keys.IsBoundByPosition(SampleCommandIds.Save));

				Assert.Contains(" / ", keys.GetDisplayText(SampleCommandIds.GoBack), "The arrows and the place of the bracket are two bindings.");

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Rebind_ToATypedShortcutByPosition_KeepsThePlaceAndWritesItsBracketedForm()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleKeyBindings keys = workbench.Commands.KeyBindings;

				string answer = await keys.RebindAsync(SampleCommandIds.FindNext, "Control+Shift+[G]");

				Assert.AreSequenceEqual(
					[PositionChord(KeyCode.G, KeyModifiers.Control | KeyModifiers.Shift)],
					keys.GetBindings(SampleCommandIds.FindNext),
					answer
				);

				Assert.IsTrue(keys.IsBoundByPosition(SampleCommandIds.FindNext));
				Assert.Contains("\"[G]\"", File.ReadAllText(Path.Combine(directory.Path, SampleFiles.KeyBindingsFileName)));
			}
		);
	}

	[TestMethod]
	public async Task Rebind_ToAShortcutByPositionThatTheCharacterOfAnotherCommandSharesOnUsQwerty_IsRefused()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleKeyBindings keys = workbench.Commands.KeyBindings;

				// Control+G is Go to line by character, and under US QWERTY the place G holds the key G.
				string answer = await keys.RebindAsync(SampleCommandIds.FindNext, "Control+[G]");

				Assert.Contains("not applied", answer);
				Assert.IsFalse(keys.IsBoundByPosition(SampleCommandIds.FindNext));
			}
		);
	}

	[TestMethod]
	public void SelectStroke_ForAPressOfAKeyWithAPlace_FollowsTheChoiceOfTheUser()
	{
		var press = new KeyPress(KeyCode.Z, KeyCode.W, KeyModifiers.Control);

		Assert.AreEqual(new KeyStroke(KeyCode.Z, KeyModifiers.Control), SampleKeyBindings.SelectStroke(press, byPosition: false));

		Assert.AreEqual(
			new KeyStroke(KeyCode.W, KeyModifiers.Control, KeyStrokeKind.Position),
			SampleKeyBindings.SelectStroke(press, byPosition: true)
		);
	}

	[TestMethod]
	public void SelectStroke_ForAKeyWithNoPlace_AlwaysBindsTheCharacter()
	{
		var press = new KeyPress(KeyCode.F5, position: null, KeyModifiers.None);

		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), SampleKeyBindings.SelectStroke(press, byPosition: true));
		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), SampleKeyBindings.SelectStroke(press, byPosition: false));
	}

	[TestMethod]
	public void SelectStroke_ForAPressWithNoKey_BindsNothingByCharacter()
	{
		var press = new KeyPress(key: null, KeyCode.Grave, KeyModifiers.None);

		Assert.IsNull(SampleKeyBindings.SelectStroke(press, byPosition: false));

		Assert.AreEqual(
			new KeyStroke(KeyCode.Grave, KeyModifiers.None, KeyStrokeKind.Position),
			SampleKeyBindings.SelectStroke(press, byPosition: true)
		);
	}
}
