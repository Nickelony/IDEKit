using Nickelony.CodeKit.Editor.Diff;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Covers the diff panel as a lookless control: its template finds every part, its look comes from keys, and its state lives in the panel.
/// </summary>
[STATestClass]
public sealed class DiffPanelThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static bool IsShown(ContentPresenter host) =>
#if AVALONIAEDIT
		host.IsVisible;
#else
		host.Visibility == Visibility.Visible;
#endif

	[TestMethod]
	public void Realize_FindsThePartsOfTheDefaultTemplate_AndShowsEachEditorInItsHost()
	{
		var panel = new DiffPanel();

		using (TestHost.Realize(panel))
		{
			Assert.AreSame(panel.OriginalEditor, panel.OriginalHostPart!.Content);
			Assert.AreSame(panel.ModifiedEditor, panel.ModifiedHostPart!.Content);
			Assert.AreSame(panel.InlineEditor, panel.InlineHostPart!.Content);
			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Realize_GivesThePanelTheLightValueOfItsBackgroundKey()
	{
		var panel = new DiffPanel();

		using (TestHost.Realize(panel))
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(panel.Background));
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnThePanel_ChangesTheBackgroundWithoutATemplate()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var panel = new DiffPanel();

		panel.Resources[EditorResourceKeys.DiffPanelBackground] = background;

		using (TestHost.Realize(panel))
			Assert.AreSame(background, panel.Background);
	}

	[TestMethod]
	public void Layout_Inline_ShowsTheInlineEditorAndHidesTheSides_AndBackAgain()
	{
		var panel = new DiffPanel { OriginalText = "one\n", ModifiedText = "two\n" };

		using (TestHost.Realize(panel))
		{
			Assert.IsTrue(IsShown(panel.OriginalHostPart!));
			Assert.IsTrue(IsShown(panel.ModifiedHostPart!));
			Assert.IsFalse(IsShown(panel.InlineHostPart!));

			panel.Layout = DiffLayoutMode.Inline;

			Assert.IsFalse(IsShown(panel.OriginalHostPart!));
			Assert.IsFalse(IsShown(panel.ModifiedHostPart!));
			Assert.IsTrue(IsShown(panel.InlineHostPart!));
			Assert.AreEqual(InlineDiffDocumentBuilder.Build(panel.Result).Text, panel.InlineEditor.Document.Text);

			panel.Layout = DiffLayoutMode.SideBySide;

			Assert.IsTrue(IsShown(panel.OriginalHostPart!));
			Assert.IsFalse(IsShown(panel.InlineHostPart!));
		}
	}

	[TestMethod]
	public void ChangingTheTextsAndTheLayout_NeverAppliesTheTemplateAgain()
	{
		var panel = new DiffPanel();

		using (TestHost.Realize(panel))
		{
			for (int round = 0; round < 20; round++)
			{
				panel.OriginalText = $"original {round}\n";
				panel.ModifiedText = $"modified {round}\n";
				panel.Layout = round % 2 == 0 ? DiffLayoutMode.Inline : DiffLayoutMode.SideBySide;
			}

			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}
}
