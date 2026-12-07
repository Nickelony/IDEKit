using Nickelony.Toolkit.FuzzyMatching;
#if AVALONIA
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using ChevronPath = Avalonia.Controls.Shapes.Path;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brush = System.Windows.Media.Brush;
using ChevronPath = System.Windows.Shapes.Path;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless row of the list: the default template finds every part, the theme gives the Light,
/// Dark and high-contrast values, a key set by the host wins without touching the template, the states of the row
/// select its look, and a list of any length applies a template for each realized slot only.
/// </summary>
[STATestClass]
public sealed class TreeListRowElementTests
{
	private static readonly TreeListViewLayout s_layout = new(RowHeight: 22.0, IndentWidth: 16.0, Width: 300.0);

	private static TreeListRow Item(string label = "file.cs", bool isSelected = false, bool isCurrent = false)
	{
		return new(Index: 0, Key: label, Kind: TreeListRowKind.Item, Depth: 1, Descriptor: new TreeListItemDescriptor(label))
		{
			IsSelected = isSelected,
			IsCurrent = isCurrent,
		};
	}

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		Assert.IsNotNull(row.IndentPart);
		Assert.IsNotNull(row.ExpanderPart);
		Assert.IsNotNull(row.ExpanderGlyphPart);
		Assert.IsNotNull(row.IconPart);
		Assert.IsNotNull(row.LabelPart);
	}

	[TestMethod]
	public void ABoundRow_ShowsItsDepthExpanderIconAndLabelInTheParts()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true, IsExpanded = true }, layout: s_layout, listHasFocus: false, iconContent: "#");

		Assert.AreEqual(16.0, row.IndentPart!.Width);
		Assert.IsTrue(IsShown(row.ExpanderGlyphPart!), "An expandable row shows its chevron.");
		Assert.IsTrue(IsQuarterTurn(row.ExpanderGlyphPart!), "An expanded row turns the chevron so that it points down.");
		Assert.AreEqual("#", row.IconPart!.Content);
		Assert.AreEqual(1, row.LabelPart!.Children.Count);
		Assert.AreEqual("file.cs", ((TextBlock)row.LabelPart.Children[0]).Text);
	}

	[TestMethod]
	public void AnImageAsIconContent_IsDrawnByAnImageOfTheDefaultTemplate()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		object source = NewImage();

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: source);
		TextBlockStyleTestHelpers.LayOut(row);

		Image image = TestHost.FindVisualDescendants<Image>(row.IconPart!).Single();

		Assert.AreSame(source, image.Source);
		Assert.IsEmpty(TestHost.FindVisualDescendants<TextBlock>(row.IconPart!), "The icon draws no text for an image.");
	}

	[TestMethod]
	public void AnElementAsIconContent_IsDrawnAsItIs()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		var icon = new Border { Width = 12.0, Height = 12.0 };

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: icon);
		TextBlockStyleTestHelpers.LayOut(row);

		Assert.AreSame(icon, TestHost.FindVisualDescendants<Border>(row.IconPart!).Single());
		Assert.IsEmpty(TestHost.FindVisualDescendants<TextBlock>(row.IconPart!));
	}

	[TestMethod]
	public void ClearingARow_LetsGoOfItsIconSoAnotherElementMayShowIt()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		var icon = new Border { Width = 12.0, Height = 12.0 };

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: icon);
		TextBlockStyleTestHelpers.LayOut(row);

		row.Clear();
		TextBlockStyleTestHelpers.LayOut(row);

		Assert.AreEqual(string.Empty, row.IconPart!.Content);
		Assert.IsEmpty(TestHost.FindVisualDescendants<Border>(row.IconPart!));
	}

	[TestMethod]
	public void AGlyphBoundAfterAnImage_ReplacesTheImageWithText()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: NewImage());
		TextBlockStyleTestHelpers.LayOut(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: "#");
		TextBlockStyleTestHelpers.LayOut(row);

		Assert.IsEmpty(TestHost.FindVisualDescendants<Image>(row.IconPart!));
		Assert.AreEqual("#", TestHost.FindVisualDescendants<TextBlock>(row.IconPart!).Single().Text);
	}

	[TestMethod]
	public void TheText_OfARow_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(
			row: Item("a/b") with
			{
				IsExpandable = true,
				IsSelected = true,
				Descriptor = new TreeListItemDescriptor("a/b") { Segments = ["a", "b"], Decoration = new TreeListDecoration { Badge = "M" } },
			},

			layout: s_layout,
			listHasFocus: true,
			iconContent: "#"
		);

		TextBlockStyleTestHelpers.LayOut(row);

		Assert.IsTrue(TestHost.FindVisualDescendants<TextBlock>(row).Count() >= 4, "The badge, the expander, the icon and the label draw text.");
		Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(row), "The text takes its foreground from the row.");
	}

	[TestMethod]
	public void ARowBoundBeforeTheTemplate_ShowsItsTextOnceTheTemplateIsApplied()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: "#");

		using IDisposable scope = TestHost.Realize(row);

		Assert.AreEqual("#", row.IconPart!.Content);
		Assert.AreEqual("file.cs", ((TextBlock)row.LabelPart!.Children[0]).Text);
	}

	[TestMethod]
	public void ACompactRow_ShowsOneTextBlockForEachSegmentAndSeparator()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(
			row: Item("a/b/c") with
			{
				Descriptor = new TreeListItemDescriptor("a/b/c") { Segments = ["a", "b", "c"] },
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		Assert.AreSequenceEqual(["a", "/", "b", "/", "c"], row.LabelPart!.Children.Cast<TextBlock>().Select(block => block.Text));
	}

	[TestMethod]
	public void ALabelThatShrinksAndGrowsAgain_StillFollowsTheForegroundOfTheRowInEveryBlock()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		TreeListRow compact = Item("a/b/c") with { Descriptor = new TreeListItemDescriptor("a/b/c") { Segments = ["a", "b", "c"] } };

		row.Bind(row: compact, layout: s_layout, listHasFocus: false, iconContent: string.Empty);
		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);
		row.Bind(row: compact, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		row.Foreground = new SolidColorBrush(Colors.Red);

		TextBlock[] blocks = [.. row.LabelPart!.Children.Cast<TextBlock>()];

		Assert.HasCount(5, blocks);
		Assert.IsTrue(blocks.All(block => ColorOf(block.Foreground) == Colors.Red), "Each block of the label follows the foreground of the row.");
	}

#if AVALONIA
	[TestMethod]
	public void ALabelTextBlockThatTheRowDrops_IsReleasedWithItsForegroundSubscription()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		WeakReference dropped = BindACompactRowThenAPlainOne(row);

		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		for (int pass = 0; pass < 3; pass++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(dropped.IsAlive, "The row still holds the text block that it removed from the label.");
		Assert.AreSequenceEqual(["file.cs"], row.LabelPart!.Children.Cast<TextBlock>().Select(static block => block.Text));
	}

	[TestMethod]
	public void ALabelPanelThatTheTemplateFillsFirst_ReleasesTheSubscriptionOfEveryBlockThatTheRowDrops()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		// A template can put a block of its own in the label panel, so the index of a block in the panel is not the index of its subscription.
		row.LabelPart!.Children.Add(new TextBlock());

		WeakReference dropped = BindACompactRowThenAPlainOne(row, droppedIndex: 1);

		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		for (int pass = 0; pass < 3; pass++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(dropped.IsAlive, "The row still holds the text block that it removed from the label.");
	}

	// The call stays out of line, so no local of the test keeps the dropped text block alive.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference BindACompactRowThenAPlainOne(TreeListRowElement row, int droppedIndex = 4)
	{
		row.Bind(
			row: Item("a/b/c") with
			{
				Descriptor = new TreeListItemDescriptor("a/b/c") { Segments = ["a", "b", "c"] },
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		var dropped = new WeakReference(row.LabelPart!.Children[droppedIndex]);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		return dropped;
	}
#endif // AVALONIA

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.ExpanderGlyphPart!.Stroke));
		Assert.AreEqual(Colors.Transparent, ColorOf(row.Background));
		Assert.AreEqual(Colors.Transparent, ColorOf(row.BorderBrush));
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "Dark", Color.FromRgb(0xD4, 0xD4, 0xD4));
		AssertValue(TreeListResourceKeys.TreeListRowElementMutedForeground, "Dark", Color.FromRgb(0x8C, 0x8C, 0x8C));
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundDimmed, "Dark", Color.FromRgb(0x8C, 0x8C, 0x8C));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelected, "Dark", Color.FromRgb(0x09, 0x4F, 0x8B));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelectedInactive, "Dark", Color.FromRgb(0x3A, 0x3D, 0x41));
		AssertValue(TreeListResourceKeys.TreeListRowElementBorderBrushCurrent, "Dark", Color.FromRgb(0x00, 0x7F, 0xD4));
		AssertValue(TreeListResourceKeys.TreeListViewBackground, "Dark", Color.FromRgb(0x25, 0x25, 0x26));
		AssertValue(TreeListResourceKeys.TreeListViewEditBackground, "Dark", Color.FromRgb(0x3C, 0x3C, 0x3C));
		AssertValue(TreeListResourceKeys.TreeListViewEditBorderBrushError, "Dark", Color.FromRgb(0xF4, 0x87, 0x71));
	}

	[TestMethod]
	public void TheHighContrastTheme_ReadsTheSystemColorsInWpf_AndGivesAFixedPaletteInAvalonia()
	{
#if AVALONIA
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "HighContrast", Color.FromRgb(0xFF, 0xFF, 0xFF));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelected, "HighContrast", Color.FromRgb(0x1A, 0xEB, 0xFF));
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundSelected, "HighContrast", Color.FromRgb(0x00, 0x00, 0x00));
		AssertValue(TreeListResourceKeys.TreeListViewBackground, "HighContrast", Color.FromRgb(0x00, 0x00, 0x00));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelectedInactive, "HighContrast", Color.FromRgb(0x66, 0x66, 0x66));
#else
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "Classic", SystemColors.WindowTextColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementMutedForeground, "Classic", SystemColors.GrayTextColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundDimmed, "Classic", SystemColors.GrayTextColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelected, "Classic", SystemColors.HighlightColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundSelected, "Classic", SystemColors.HighlightTextColor);
		AssertValue(TreeListResourceKeys.TreeListViewBackground, "Classic", SystemColors.WindowColor);

		// A selected row without the focus keeps the text color, so its fill is that color, translucent, over the window; the control color equals the window in a black theme.
		ResourceDictionary classic = new()
		{
			Source = new Uri("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Classic.xaml"),
		};

		var inactive = (SolidColorBrush)classic[TreeListResourceKeys.TreeListRowElementBackgroundSelectedInactive];

		Assert.AreEqual(SystemColors.WindowTextColor, inactive.Color);
		Assert.AreEqual(0.45, inactive.Opacity);

		// The text selection of the rename box is the highlight at a strength where the window text still reads on it.
		var selection = (SolidColorBrush)classic[TreeListResourceKeys.TreeListViewEditSelectionBrush];

		Assert.AreEqual(SystemColors.HighlightColor, selection.Color);
		Assert.AreEqual(0.55, selection.Opacity);

		// The warning border reads Highlight, which differs from the error border (WindowText) and from the focus border (HotTrack) in a black and a white theme.
		AssertValue(TreeListResourceKeys.TreeListViewEditBorderBrushError, "Classic", SystemColors.WindowTextColor);
		AssertValue(TreeListResourceKeys.TreeListViewEditBorderBrushWarning, "Classic", SystemColors.HighlightColor);
#endif // AVALONIA
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Resources[TreeListResourceKeys.TreeListRowElementForeground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(row);

		Assert.AreEqual(Colors.Magenta, ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.ExpanderGlyphPart!.Stroke), "Only the overridden key changes.");
	}

	[TestMethod]
	public void APropertyOfTheHost_WinsOverTheTheme()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Foreground = new SolidColorBrush(Colors.Orange);

		using IDisposable scope = TestHost.Realize(row);

		Assert.AreEqual(Colors.Orange, ColorOf(row.Foreground));
	}

	[TestMethod]
	public void ASelectedRow_TakesTheSelectionColors_AndTheRestingOnesWhileTheListHasNoFocus()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(isSelected: true), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.IsTrue(row.IsSelected);
		Assert.IsTrue(row.IsSelectionActive);
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), ColorOf(row.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(row.ExpanderGlyphPart!.Stroke));

		row.Bind(row: Item(isSelected: true), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsFalse(row.IsSelectionActive);
		Assert.AreEqual(Color.FromRgb(0xE0, 0xE0, 0xE0), ColorOf(row.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.AreEqual(Colors.Transparent, ColorOf(row.Background));
	}

	[TestMethod]
	public void TheCurrentRow_ShowsItsOutlineOnlyWhileTheListHasTheFocus()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(isCurrent: true), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.IsTrue(row.IsCurrent);
		Assert.AreEqual(Color.FromRgb(0x00, 0x5A, 0x9E), ColorOf(row.BorderBrush));

		row.Bind(row: Item(isCurrent: true), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(Colors.Transparent, ColorOf(row.BorderBrush));
	}

	[TestMethod]
	public void ARowThatIsNoItem_IsMuted_AndAReadOnlyItemIsItalic()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { Kind = TreeListRowKind.Loading }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsTrue(row.IsMuted);
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.Foreground));
		Assert.IsTrue(IsItalic(row));

		row.Bind(
			row: Item() with
			{
				Descriptor = new TreeListItemDescriptor("file.cs") { IsReadOnly = true },
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		Assert.IsFalse(row.IsMuted);
		Assert.IsTrue(row.IsReadOnly);
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));
		Assert.IsTrue(IsItalic(row));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsFalse(IsItalic(row));
	}

	[TestMethod]
	public void TheHoverKey_ByDefault_IsTransparent_SoAHoveredRowLooksAsItDidBeforeTheKeyExisted()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Resources[TreeListResourceKeys.TreeListRowElementBackground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: true, iconContent: string.Empty);
		SetHover(row, isHovered: true);

		Assert.AreEqual(Colors.Transparent, HoverOf(row), "The default paints nothing over the row.");
		Assert.AreEqual(Colors.Magenta, ColorOf(row.Background), "The background that a host gave the row stays under the hover.");
	}

	[TestMethod]
	public void AHoveredRow_TakesTheHoverKeyOfTheHost_UnlessItIsSelected_AndLosesItWhenThePointerLeaves()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Resources[TreeListResourceKeys.TreeListRowElementBackgroundHover] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.IsNull(HoverOf(row));

		SetHover(row, isHovered: true);

		Assert.AreEqual(Colors.Magenta, HoverOf(row));
		Assert.AreEqual(Colors.Transparent, ColorOf(row.Background), "The hover is painted over the row and leaves its background alone.");

		row.Bind(row: Item(isSelected: true), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.IsNull(HoverOf(row), "A selected row shows no hover.");
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), ColorOf(row.Background));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: true, iconContent: string.Empty);

		Assert.AreEqual(Colors.Magenta, HoverOf(row));

		SetHover(row, isHovered: false);

		Assert.IsNull(HoverOf(row));
	}

	[TestMethod]
	public void AReadOnlyItem_WhenTheHostSetsTheReadOnlyFontStyleToNormal_IsNoLongerItalic()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

#if AVALONIA
		row.Resources[TreeListResourceKeys.TreeListRowElementReadOnlyFontStyle] = FontStyle.Normal;
#else
		row.Resources[TreeListResourceKeys.TreeListRowElementReadOnlyFontStyle] = FontStyles.Normal;
#endif // AVALONIA

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(
			row: Item() with
			{
				Descriptor = new TreeListItemDescriptor("file.cs") { IsReadOnly = true },
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		Assert.IsTrue(row.IsReadOnly);
		Assert.IsFalse(IsItalic(row), "The row stays read-only and the font style follows the key.");

		row.Bind(row: Item() with { Kind = TreeListRowKind.Loading }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsTrue(IsItalic(row), "A loading row keeps its own italic.");
	}

	[TestMethod]
	public void TheExpanderPlace_OfAList_TakesTheKeyOfTheHost_OrElseTheFontOfTheList_AndFollowsTheirChanges()
	{
		using ViewTestHost host = new([.. Enumerable.Range(0, 3).Select(index => new FakeViewNode($"item{index}"))]);

		host.View.FontSize = 14.0;
		host.View.Refresh();

		TreeListRowElement row = host.View.RealizedRows.First();

		Assert.AreEqual(TreeListRowElement.ExpanderWidth, row.ExpanderPart!.Width, "Without the key the place is as wide as the font of the list asks, and no less than 16.");

		host.View.Resources[TreeListResourceKeys.TreeListRowElementExpanderFontSize] = 30.0;

		Assert.AreEqual(30.0, row.ExpanderPart.Width, "A key that arrives refreshes the list and widens the place.");

		host.View.Resources.Remove(TreeListResourceKeys.TreeListRowElementExpanderFontSize);

		Assert.AreEqual(TreeListRowElement.ExpanderWidth, row.ExpanderPart.Width, "A key that goes puts the font of the list back.");

		host.View.FontSize = 24.0;

		Assert.AreEqual(24.0, row.ExpanderPart.Width, "A new font size of the list refreshes the list.");
	}

	[TestMethod]
	public void TheExpander_OfAListWhoseFontSizeIsInherited_FollowsTheFontSizeOfTheAncestor()
	{
		using ViewTestHost host = new([.. Enumerable.Range(0, 3).Select(index => new FakeViewNode($"item{index}"))]);

		TreeListRowElement row = host.View.RealizedRows.First();

#if AVALONIA
		host.Window.FontSize = 26.0;
#else
		Border ancestor = new() { Child = host.View };
		TextElement.SetFontSize(ancestor, 26.0);
#endif // AVALONIA

		Assert.AreEqual(26.0, host.View.FontSize, "The list inherits the size of its ancestor.");
		Assert.AreEqual(26.0, row.ExpanderPart!.Width, "The place follows the inherited size.");
	}

	[TestMethod]
	public void TheExpander_OfAList_TakesTheKeyOfAResourceDictionaryAboveTheList()
	{
		using ViewTestHost host = new([.. Enumerable.Range(0, 3).Select(index => new FakeViewNode($"item{index}"))]);

		TreeListRowElement row = host.View.RealizedRows.First();

#if AVALONIA
		// An Avalonia list reads the resources of the application, which a test of that engine reaches through its application object.
		var resources = Application.Current!.Resources;
#else
		// A WPF test runs without an application, so the dictionary of an ancestor stands for the resources above the list.
		Border ancestor = new() { Child = host.View };
		var resources = ancestor.Resources;
#endif // AVALONIA

		try
		{
			resources[TreeListResourceKeys.TreeListRowElementExpanderFontSize] = 30.0;

			Assert.AreEqual(30.0, row.ExpanderPart!.Width, "A key that a dictionary above the list holds refreshes the list.");
		}
		finally
		{
#if AVALONIA
			_ = resources.Remove(TreeListResourceKeys.TreeListRowElementExpanderFontSize);
#else
			resources.Remove(TreeListResourceKeys.TreeListRowElementExpanderFontSize);
#endif // AVALONIA
		}

		Assert.AreNotEqual(30.0, row.ExpanderPart.Width, "A key that goes puts the font of the list back.");
	}

	[TestMethod]
	public void TheChevron_IsAPathOfTheGeometryKey_4By6_StrokedWithTheMutedForeground()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		ChevronPath chevron = row.ExpanderGlyphPart!;

		Assert.IsNotNull(chevron.Data, "The default theme defines the geometry key.");
		Assert.AreEqual(4.0, chevron.Data.Bounds.Width);
		Assert.AreEqual(6.0, chevron.Data.Bounds.Height);
		Assert.AreEqual(1.4, chevron.StrokeThickness);
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(chevron.Stroke), "The stroke is the foreground that the expander had.");
		Assert.IsTrue(IsShown(chevron));
		Assert.IsFalse(IsQuarterTurn(chevron), "A collapsed row leaves the chevron pointing right.");
	}

	[TestMethod]
	public void TheChevron_TurnsAQuarterWhileTheRowIsExpanded_AndTurnsBack()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true, IsExpanded = true }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsTrue(IsQuarterTurn(row.ExpanderGlyphPart!));

		row.Bind(row: Item() with { IsExpandable = true, IsExpanded = false }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsFalse(IsQuarterTurn(row.ExpanderGlyphPart!));

		row.Bind(row: Item() with { IsExpandable = false }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsFalse(IsShown(row.ExpanderGlyphPart!), "A row that cannot expand shows no chevron, and its place stays.");
		Assert.AreEqual(TreeListRowElement.ExpanderWidth, row.ExpanderPart!.Width);
	}

	[TestMethod]
	public void AGeometryOfTheHost_ReplacesTheChevron()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		var own = Geometry.Parse("M 0,0 L 8,4 L 0,8");

		row.Resources[TreeListResourceKeys.TreeListRowElementExpanderGeometry] = own;

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreSame(own, row.ExpanderGlyphPart!.Data, "The path draws the geometry that the host mapped to the key.");
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.ExpanderGlyphPart.Stroke), "Only the geometry changes.");
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void TheChevronOfTheDefaultTheme_IsCenteredInThePlace_WhetherTheRowIsCollapsedOrExpanded(bool isExpanded)
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		AssertChevronCentered(row, isExpanded);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void TheChevronOfAHostGeometryInTheDesignBox_IsCenteredInThePlace_WhetherTheRowIsCollapsedOrExpanded(bool isExpanded)
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		// The chevron that the DarkUI themes draw, in the box of 8 by 8 that they design it in.
		row.Resources[TreeListResourceKeys.TreeListRowElementExpanderGeometry] = Geometry.Parse("M 2,1 L 6,4 L 2,7");

		using IDisposable scope = TestHost.Realize(row);

		AssertChevronCentered(row, isExpanded);
	}

	[TestMethod]
	public void ATemplateThatStillNamesATextBlockAsThePlace_KeepsThePlaceAndShowsNoChevron()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

#if AVALONIA
		row.Template = new FuncControlTemplate<TreeListRowElement>(
			(owner, scope) =>
			{
				TextBlock place = new() { Name = TreeListRowElement.ExpanderPartName };

				scope.Register(TreeListRowElement.ExpanderPartName, place);
				return place;
			}
		);
#else
		row.Template = new ControlTemplate(typeof(TreeListRowElement))
		{
			VisualTree = new FrameworkElementFactory(typeof(TextBlock), TreeListRowElement.ExpanderPartName),
		};
#endif // AVALONIA

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true }, layout: s_layout with { ExpanderWidth = 30.0 }, listHasFocus: false, iconContent: string.Empty);

		Assert.IsInstanceOfType<TextBlock>(row.ExpanderPart, "The part that a template names is the place, whatever its type.");
		Assert.AreEqual(30.0, row.ExpanderPart.Width, "The place keeps its width, so the label does not shift away from the hit area.");
		Assert.IsNull(row.ExpanderGlyphPart, "The template has no chevron.");
	}

	[TestMethod]
	public void TheExpanderPlace_TakesTheWidthOfTheLayout_SoALargerTriangleIsNotClipped()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(TreeListRowElement.ExpanderWidth, row.ExpanderPart!.Width);

		row.Bind(row: Item(), layout: s_layout with { ExpanderWidth = 30.0 }, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(30.0, row.ExpanderPart.Width);
	}

	[TestMethod]
	public void ADimmedRow_TakesTheDimmedForeground_AndASelectedOneKeepsTheSelectionColors()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { Decoration = TreeListDecoration.Dimmed }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(TreeListDecorationKind.Dimmed, row.DecorationKind);
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.Foreground));
		Assert.IsFalse(row.IsReadOnly);
		Assert.IsFalse(IsItalic(row));

		row.Bind(
			row: Item(isSelected: true) with
			{
				Decoration = TreeListDecoration.Dimmed,
			},

			layout: s_layout,
			listHasFocus: true,
			iconContent: string.Empty
		);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(row.Foreground));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual(TreeListDecorationKind.None, row.DecorationKind);
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));
	}

	[TestMethod]
	public void TheBadgeOfADecoration_ShowsInItsPart_AndTheTooltipJoinsTheOneOfTheItem()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		Assert.IsNotNull(row.BadgePart);

		row.Bind(
			row: Item() with
			{
				Descriptor = new TreeListItemDescriptor("file.cs") { Tooltip = "work/file.cs" },
				Decoration = new TreeListDecoration { Badge = "M", Tooltip = "Modified" },
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		Assert.AreEqual("M", row.BadgePart!.Text);
		Assert.IsTrue(IsShown(row.BadgePart));
		Assert.AreEqual("work/file.cs" + Environment.NewLine + "Modified", TooltipOf(row));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.IsFalse(IsShown(row.BadgePart));
		Assert.IsNull(TooltipOf(row));
	}

	[TestMethod]
	public void TheCharactersTheFilterMatched_ShowAsBoldRunsAndAnUnmatchedRowShowsPlainText()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(
			row: Item("file.cs") with
			{
				MatchRanges = [new MatchRange(0, 1), new MatchRange(5, 2)],
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		Assert.AreSequenceEqual([new HighlightRun("f", true), new HighlightRun("ile.", false), new HighlightRun("cs", true)], RunsOf((TextBlock)row.LabelPart!.Children[0]));

		row.Bind(row: Item("file.cs"), layout: s_layout, listHasFocus: false, iconContent: string.Empty);

		Assert.AreEqual("file.cs", ((TextBlock)row.LabelPart!.Children[0]).Text);
		Assert.AreSequenceEqual([new HighlightRun("file.cs", false)], RunsOf((TextBlock)row.LabelPart.Children[0]));
	}

	[TestMethod]
	public void ARangeOfACompactLabel_LandsOnTheSegmentsItCovers()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		// The label is src/main/java, and the range covers "c/ma" and so the end of one segment, the slash and the start of the next.
		TreeListItemDescriptor descriptor = new("src/main/java") { Segments = ["src", "main", "java"] };

		row.Bind(
			row: Item() with
			{
				Descriptor = descriptor,
				MatchRanges = [new MatchRange(2, 4)],
			},

			layout: s_layout,
			listHasFocus: false,
			iconContent: string.Empty
		);

		TextBlock[] blocks = [.. row.LabelPart!.Children.Cast<TextBlock>()];

		Assert.AreSequenceEqual([new HighlightRun("sr", false), new HighlightRun("c", true)], RunsOf(blocks[0]));
		Assert.AreSequenceEqual([new HighlightRun("ma", true), new HighlightRun("in", false)], RunsOf(blocks[2]));
		Assert.AreSequenceEqual([new HighlightRun("java", false)], RunsOf(blocks[4]));
	}

	[TestMethod]
	public void AListOfAnyLength_AppliesATemplateOnceForEachRealizedSlot_AndScrollingAppliesNone()
	{
		using ViewTestHost shortList = new(Flat(40));
		using ViewTestHost longList = new(Flat(100_000));

		int applications = longList.View.RowTemplateApplyCount;

		Assert.AreEqual(longList.View.RealizedRowCount, applications);
		Assert.AreEqual(shortList.View.RowTemplateApplyCount, applications, "The slots of a viewport do not depend on the length of the list.");

		for (int step = 0; step < 200; step++)
			longList.View.HandleWheel(1);

		longList.View.Controller.SelectRow(120, InputModifiers.None);

		Assert.AreEqual(applications, longList.View.RowTemplateApplyCount);
		Assert.AreEqual(applications, longList.View.RealizedRowCount);
	}

	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	private static void AssertValue(object key, string variant, Color expected)
	{
#if AVALONIA
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		ThemeVariant themeVariant =
			variant == "HighContrast" ? ThemeVariantResolver.HighContrast : (variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);

		row.TryFindResource(key, themeVariant, out object? value);

		Assert.AreEqual(expected, ColorOf((Brush?)value));
#else
		Uri address =
			variant == "Dark"
				? TreeListResourceKeys.DarkThemeUri
				: new Uri("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Classic.xaml");

		Assert.AreEqual(expected, ColorOf((Brush?)new ResourceDictionary { Source = address }[key]));
#endif // AVALONIA
	}

	private static bool IsShown(TextBlock block)
	{
#if AVALONIA
		return block.IsVisible;
#else
		return block.Visibility == Visibility.Visible;
#endif // AVALONIA
	}

	private static string? TooltipOf(TreeListRowElement row)
	{
#if AVALONIA
		return ToolTip.GetTip(row) as string;
#else
		return row.ToolTip as string;
#endif // AVALONIA
	}

	// The text of a block cut into the runs it shows, each marked highlighted when it is bold.
	private static HighlightRun[] RunsOf(TextBlock block)
	{
		if (block.Inlines is not { Count: > 0 } inlines)
			return [new HighlightRun(block.Text ?? string.Empty, IsHighlighted: false)];

#if AVALONIA
		FontWeight bold = FontWeight.Bold;
#else
		FontWeight bold = FontWeights.Bold;
#endif // AVALONIA

		return [.. inlines.OfType<Run>().Select(run => new HighlightRun(run.Text ?? string.Empty, run.FontWeight == bold))];
	}

	// The panel of the template that carries the hover brush, which no host reads, so the test finds it by its name.
	private static Panel HoverPart(TreeListRowElement row) =>
		TestHost.FindVisualDescendants<DockPanel>(row).Single(panel => panel.Name == "Hover");

	// The color that the hover paints over the row, or null while it paints nothing.
	private static Color? HoverOf(TreeListRowElement row) => HoverPart(row).Background is { } brush ? ColorOf(brush) : null;

	// The pointer cannot be moved over a row of a test, so the state that the pointer sets is set directly.
	private static void SetHover(TreeListRowElement row, bool isHovered)
	{
#if AVALONIA
		((IPseudoClasses)row.Classes).Set(":pointerover", isHovered);
#else
		var key = (DependencyPropertyKey)typeof(UIElement)
			.GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!
			.GetValue(null)!;

		row.SetValue(key, isHovered);
#endif // AVALONIA
	}

	// The center of the geometry, taken through the transform of the path to the place, is where the chevron is drawn: it has to be the center of
	// the place, and the same one whether the row turned the chevron or not.
	private static void AssertChevronCentered(TreeListRowElement row, bool isExpanded)
	{
		row.Bind(row: Item() with { IsExpandable = true, IsExpanded = isExpanded }, layout: s_layout, listHasFocus: false, iconContent: string.Empty);

#if AVALONIA
		row.Measure(new Size(300.0, 22.0));
		row.Arrange(new Rect(x: 0.0, y: 0.0, width: 300.0, height: 22.0));
#else
		row.Measure(new Size(300.0, 22.0));
		row.Arrange(new Rect(x: 0.0, y: 0.0, width: 300.0, height: 22.0));
		row.UpdateLayout();
#endif // AVALONIA

		ChevronPath chevron = row.ExpanderGlyphPart!;
		Element place = row.ExpanderPart!;
		Rect bounds = chevron.Data!.Bounds;
		Point center = new(bounds.X + (bounds.Width / 2.0), bounds.Y + (bounds.Height / 2.0));

#if AVALONIA
		Point drawn = chevron.TransformToVisual(place)!.Value.Transform(center);
		Size size = place.Bounds.Size;
#else
		Point drawn = chevron.TransformToVisual(place).Transform(center);
		Size size = new(place.ActualWidth, place.ActualHeight);
#endif // AVALONIA

		Assert.AreEqual(size.Width / 2.0, drawn.X, 0.1, $"The chevron is centered across the place (expanded: {isExpanded}).");
		Assert.AreEqual(size.Height / 2.0, drawn.Y, 0.1, $"The chevron is centered along the place (expanded: {isExpanded}).");
	}

	private static bool IsShown(ChevronPath chevron)
	{
#if AVALONIA
		return chevron.IsVisible;
#else
		return chevron.Visibility == Visibility.Visible;
#endif // AVALONIA
	}

	private static bool IsQuarterTurn(ChevronPath chevron) => chevron.RenderTransform is RotateTransform { Angle: 90.0 };

	private static bool IsItalic(TreeListRowElement row)
	{
#if AVALONIA
		return row.FontStyle == FontStyle.Italic;
#else
		return row.FontStyle == FontStyles.Italic;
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

	// A small image of the engine, which the default template of the icon draws with an image element.
	private static object NewImage()
	{
#if AVALONIA
		return new EmptyImage();
#else
		return BitmapSource.Create(pixelWidth: 2, pixelHeight: 2, dpiX: 96.0, dpiY: 96.0, PixelFormats.Gray8, palette: null, new byte[4], stride: 2);
#endif // AVALONIA
	}

#if AVALONIA
	private sealed class EmptyImage : IImage
	{
		public Size Size => new(2.0, 2.0);

		public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) { }
	}
#endif // AVALONIA
}
