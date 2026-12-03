using Nickelony.CodeKit.Editor.Diff;
#if AVALONIA
using Avalonia;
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

#endif // AVALONIA

/// <summary>
/// Covers the merge panel as a lookless control: its template finds every part, its look comes from keys, and its state
/// lives in the panel.
/// </summary>
[STATestClass]
public sealed class MergePanelThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	// A WPF control that no window shows is never visible, so the visibility of its own parts is what shows or hides a pane.
	private static bool IsShown(ContentPresenter host, MergePanel panel)
	{
#if AVALONIA
		return host.IsEffectivelyVisible;
#else
		for (DependencyObject? current = host; current is not null && !ReferenceEquals(current, panel); current = VisualTreeHelper.GetParent(current))
		{
			if (current is UIElement { Visibility: not Visibility.Visible })
				return false;
		}

		return true;
#endif
	}

	private static double BaseColumnWidth(MergePanel panel) => panel.SidesPart!.ColumnDefinitions[MergePanel.BaseColumnIndex].Width.Value;

	[TestMethod]
	public void Realize_FindsThePartsOfTheDefaultTemplate_AndShowsEachEditorInItsHost()
	{
		var panel = new MergePanel();

		using (TestHost.Realize(panel))
		{
			Assert.AreSame(panel.IncomingEditor, panel.IncomingHostPart!.Content);
			Assert.AreSame(panel.CurrentEditor, panel.CurrentHostPart!.Content);
			Assert.AreSame(panel.BaseEditor, panel.BaseHostPart!.Content);
			Assert.AreSame(panel.ResultEditor, panel.ResultHostPart!.Content);
			Assert.IsNotNull(panel.SidesPart);
			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Realize_GivesThePanelAndItsCaptionsTheLightValuesOfTheirKeys()
	{
		var panel = new MergePanel();

		using (TestHost.Realize(panel))
		{
			TextBlock title = TestHost.FindVisualDescendants<TextBlock>(panel).First(block => block.Text == "Incoming");

			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(panel.Background));
			Assert.AreEqual(Color.FromRgb(0x61, 0x61, 0x61), ColorOf(title.Foreground));
			Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(title.Background));
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnThePanel_ChangesTheCaptionWithoutATemplate()
	{
		Brush foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var panel = new MergePanel();

		panel.Resources[EditorResourceKeys.MergePanelCaptionForeground] = foreground;

		using (TestHost.Realize(panel))
		{
			TextBlock title = TestHost.FindVisualDescendants<TextBlock>(panel).First(block => block.Text == "Result");
			Assert.AreSame(foreground, title.Foreground);
		}
	}

	[TestMethod]
	public void Titles_Assigned_ReachTheCaptionsOfTheTemplate()
	{
		var panel = new MergePanel
		{
			IncomingTitle = "Theirs",
			CurrentTitle = "Ours",
			BaseTitle = "Ancestor",
			ResultTitle = "Merged",
		};

		using (TestHost.Realize(panel))
		{
			string[] captions = [.. TestHost.FindVisualDescendants<TextBlock>(panel).Select(block => block.Text ?? string.Empty)];
			CollectionAssert.IsSubsetOf(new[] { "Theirs", "Ours", "Ancestor", "Merged" }, captions);
		}
	}

	[TestMethod]
	public void ShowBase_ShowsTheBasePaneAndGivesItItsColumn_AndHidesThemAgain()
	{
		var panel = new MergePanel();

		using (TestHost.Realize(panel))
		{
			Assert.IsFalse(IsShown(panel.BaseHostPart!, panel));
			Assert.AreEqual(0.0, BaseColumnWidth(panel));

			panel.ShowBase = true;

			Assert.IsTrue(IsShown(panel.BaseHostPart!, panel));
			Assert.AreEqual(1.0, BaseColumnWidth(panel));

			panel.ShowBase = false;

			Assert.IsFalse(IsShown(panel.BaseHostPart!, panel));
			Assert.AreEqual(0.0, BaseColumnWidth(panel));
		}
	}

	[TestMethod]
	public void ShowBase_BeforeTheTemplateIsApplied_GivesTheBaseColumnItsWidthWhenItIs()
	{
		var panel = new MergePanel { ShowBase = true };

		using (TestHost.Realize(panel))
			Assert.AreEqual(1.0, BaseColumnWidth(panel));
	}

	[TestMethod]
	public void SettingAMergeAndResolving_NeverApplyTheTemplateAgain()
	{
		var panel = new MergePanel();

		using (TestHost.Realize(panel))
		{
			for (int round = 0; round < 10; round++)
			{
				panel.SetMerge("a\nb\nc\n", $"a\nX{round}\nc\n", $"a\nY{round}\nc\n");
				panel.ResolveAtCaret(MergeResolution.AcceptCurrent);
			}

			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}
}
