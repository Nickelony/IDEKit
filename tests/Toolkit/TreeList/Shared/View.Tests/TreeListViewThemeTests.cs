#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless frame of the list: the default template finds every part, the theme gives the Light values,
/// a key set by the host wins without touching the template, and the states of the rename box and the filter box select
/// their outlines.
/// </summary>
[STATestClass]
public sealed class TreeListViewThemeTests
{
	private static FakeViewNode[] Tree()
	{
		return
		[
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	private static void OpenRename(ViewTestHost host, int row)
	{
		host.Press(row);
		host.Release(row);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None)));
	}

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		using ViewTestHost host = new(Tree());

		TreeListView view = new(host.Controller);

		using IDisposable scope = TestHost.Realize(view);

		Assert.IsNotNull(view.CanvasPart);
		Assert.IsNotNull(view.VerticalScrollPart);
		Assert.IsNotNull(view.RenameBox.EditBox);
		Assert.IsNotNull(view.RenameBox.MessageFrame);
		Assert.IsNotNull(view.RenameBox.MessageText);
		Assert.IsNotNull(view.FilterBox.FilterBox);
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		using ViewTestHost host = new(Tree());

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(host.View.Background));
		Assert.AreEqual(Colors.Transparent, ColorOf(host.View.BorderBrush));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(host.View.RenameBox.EditBox.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(host.View.RenameBox.EditBox.Foreground));
		Assert.AreEqual(Color.FromRgb(0x00, 0x5A, 0x9E), ColorOf(host.View.RenameBox.EditBox.BorderBrush));
		Assert.AreEqual(Color.FromRgb(0x00, 0x5A, 0x9E), ColorOf(host.View.FilterBox.FilterBox.BorderBrush));
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		using ViewTestHost host = new(Tree());

		TreeListView view = new(host.Controller);

		view.Resources[TreeListResourceKeys.TreeListViewBackground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(view);

		Assert.AreEqual(Colors.Magenta, ColorOf(view.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(view.RenameBox.EditBox.Background), "Only the overridden key changes.");
	}

	[TestMethod]
	public void APropertyOfTheHost_WinsOverTheTheme()
	{
		using ViewTestHost host = new(Tree());

		TreeListView view = new(host.Controller) { Background = new SolidColorBrush(Colors.Orange) };

		using IDisposable scope = TestHost.Realize(view);

		Assert.AreEqual(Colors.Orange, ColorOf(view.Background));
	}

	[TestMethod]
	public void RowHeightAndIndentWidth_AreProperties_AndRejectValuesThatNoLayoutCanUse()
	{
		using ViewTestHost host = new(Tree());

		Assert.AreEqual(22.0, host.View.RowHeight);
		Assert.AreEqual(16.0, host.View.IndentWidth);

		Assert.ThrowsExactly<ArgumentException>(() => host.View.RowHeight = 0.0);
		Assert.ThrowsExactly<ArgumentException>(() => host.View.RowHeight = double.NaN);
		Assert.ThrowsExactly<ArgumentException>(() => host.View.IndentWidth = -1.0);

		host.View.RowHeight = 30.0;
		host.View.IndentWidth = 0.0;

		Assert.AreEqual(30.0, host.View.RowHeight);
		Assert.AreEqual(0.0, host.View.IndentWidth);
		Assert.AreEqual(4, host.View.VisibleRowCount, "The viewport of 110 holds three and a half rows of 30, and the half row counts.");
	}

	[TestMethod]
	public void AnErrorOfTheRenameBox_SelectsTheOutlineAndTheMessageOfAnError_AndAWarningThoseOfAWarning()
	{
		using ViewTestHost host = new(Tree());

		host.EditPolicy.Issue = new TreeListEditIssue(TreeListEditSeverity.Error, "The name is taken.");
		OpenRename(host, 2);
		host.View.RenameBox.EditBox.Text = "src";
		DispatcherTestHelpers.PumpUntil(() => host.Controller.Edit?.Issue is not null);

		Assert.IsTrue(host.View.HasEditError);
		Assert.IsFalse(host.View.HasEditWarning);
		Assert.AreEqual(Color.FromRgb(0xC4, 0x2B, 0x1C), ColorOf(host.View.RenameBox.EditBox.BorderBrush));
		Assert.AreEqual(Color.FromRgb(0xC4, 0x2B, 0x1C), ColorOf(host.View.RenameBox.MessageText.Foreground));
		Assert.AreEqual("The name is taken.", host.View.RenameBox.MessageText.Text);

		host.EditPolicy.Issue = new TreeListEditIssue(TreeListEditSeverity.Warning, "The name is odd.");
		host.View.RenameBox.EditBox.Text = "sr";

		DispatcherTestHelpers.PumpUntil(() => host.Controller.Edit?.Issue?.Severity == TreeListEditSeverity.Warning);

		Assert.IsFalse(host.View.HasEditError);
		Assert.IsTrue(host.View.HasEditWarning);
		Assert.AreEqual(Color.FromRgb(0x9D, 0x5D, 0x00), ColorOf(host.View.RenameBox.EditBox.BorderBrush));

		host.Controller.CancelEdit();

		Assert.IsFalse(host.View.HasEditError);
		Assert.IsFalse(host.View.HasEditWarning);
	}

	[TestMethod]
	public void AFilterThatNoRowMatches_SelectsTheOutlineOfAnError()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SetFilterText("zzz");

		Assert.AreEqual(0, host.Controller.RowCount);
		Assert.IsTrue(host.View.HasNoMatches);
		Assert.AreEqual(Color.FromRgb(0xC4, 0x2B, 0x1C), ColorOf(host.View.FilterBox.FilterBox.BorderBrush));

		host.Controller.SetFilterText("readme");

		Assert.IsFalse(host.View.HasNoMatches);
		Assert.AreEqual(Color.FromRgb(0x00, 0x5A, 0x9E), ColorOf(host.View.FilterBox.FilterBox.BorderBrush));
	}

	[TestMethod]
	public void TheSelectionForegroundKeyOfTheHost_ReachesTheRenameBoxAndTheFilterBox()
	{
		using ViewTestHost host = new(Tree());

		TreeListView view = new(host.Controller);

		view.Resources[TreeListResourceKeys.TreeListViewEditSelectionForeground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(view);

		Assert.AreEqual(Colors.Magenta, ColorOf(SelectionForegroundOf(view.RenameBox.EditBox)));
		Assert.AreEqual(Colors.Magenta, ColorOf(SelectionForegroundOf(view.FilterBox.FilterBox)));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(view.RenameBox.EditBox.Foreground), "Only the selected text changes.");
	}

	[TestMethod]
	public void WithoutAKeyOfTheHost_TheSelectedTextOfTheBoxesLooksAsItDidBeforeTheKeyExisted()
	{
		using ViewTestHost host = new(Tree());

		TreeListView view = new(host.Controller);

		using IDisposable scope = TestHost.Realize(view);

		TextBox plain = new();

		using IDisposable plainScope = TestHost.Realize(plain);

		Assert.AreEqual(
			SelectionForegroundOf(plain),
			SelectionForegroundOf(view.RenameBox.EditBox),
			"The rename box keeps the selection text of a plain text box."
		);

		Assert.AreEqual(SelectionForegroundOf(plain), SelectionForegroundOf(view.FilterBox.FilterBox));
	}

#if !AVALONIA
	// WPF draws the selection over the text and ignores the selection text brush by default, so the opacity of the fill is what keeps the text
	// readable under a host that maps an opaque selection color.
	[TestMethod]
	public void TheSelectionOpacityKey_DefaultsToOne_AndReachesTheRenameBoxAndTheFilterBox()
	{
		using ViewTestHost host = new(Tree());

		TreeListView plain = new(host.Controller);

		using IDisposable plainScope = TestHost.Realize(plain);

		Assert.AreEqual(1.0, plain.RenameBox.EditBox.SelectionOpacity, "The default themes keep the look they had, with the translucency in the brush.");
		Assert.AreEqual(1.0, plain.FilterBox.FilterBox.SelectionOpacity);

		TreeListView tuned = new(host.Controller);

		tuned.Resources[TreeListResourceKeys.TreeListViewEditSelectionOpacity] = 0.4;

		using IDisposable tunedScope = TestHost.Realize(tuned);

		Assert.AreEqual(0.4, tuned.RenameBox.EditBox.SelectionOpacity);
		Assert.AreEqual(0.4, tuned.FilterBox.FilterBox.SelectionOpacity);
	}

#endif // AVALONIA
	private static Brush? SelectionForegroundOf(TextBox box)
	{
#if AVALONIA
		return box.SelectionForegroundBrush;
#else
		return box.SelectionTextBrush;
#endif // AVALONIA
	}

	private static Color ColorOf(Brush? brush)
	{
#if AVALONIA
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIA
	}
}
