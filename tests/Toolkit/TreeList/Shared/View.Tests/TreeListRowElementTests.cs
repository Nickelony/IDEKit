#if AVALONIATREELIST
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST

/// <summary>
/// Verifies the lookless row of the list: the default template finds every part, the theme gives the Light, Dark and high-contrast values,
/// a key set by the host wins without touching the template, the states of the row select its look, and a list of any length applies a template
/// for each realized slot only.
/// </summary>
[STATestClass]
public sealed class TreeListRowElementTests
{
	private static readonly TreeListViewLayout s_layout = new(RowHeight: 22.0, IndentWidth: 16.0, Width: 300.0);

	private static TreeListRow Item(string label = "file.cs", bool isSelected = false, bool isFocused = false) =>
		new(Index: 0, Key: label, Kind: TreeListRowKind.Item, Depth: 1, Descriptor: new TreeListItemDescriptor(label)) { IsSelected = isSelected, IsFocused = isFocused };

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		Assert.IsNotNull(row.IndentPart);
		Assert.IsNotNull(row.ExpanderPart);
		Assert.IsNotNull(row.IconPart);
		Assert.IsNotNull(row.LabelPart);
	}

	[TestMethod]
	public void ABoundRow_ShowsItsDepthExpanderIconAndLabelInTheParts()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { IsExpandable = true, IsExpanded = true }, layout: s_layout, listHasFocus: false, iconGlyph: "#");

		Assert.AreEqual(16.0, row.IndentPart!.Width);
		Assert.AreEqual(char.ConvertFromUtf32(0x25BE), row.ExpanderPart!.Text);
		Assert.AreEqual("#", row.IconPart!.Content);
		Assert.AreEqual(1, row.LabelPart!.Children.Count);
		Assert.AreEqual("file.cs", ((TextBlock)row.LabelPart.Children[0]).Text);
	}

	[TestMethod]
	public void ARowBoundBeforeTheTemplate_ShowsItsTextOnceTheTemplateIsApplied()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconGlyph: "#");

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

		row.Bind(row: Item("a/b/c") with { Descriptor = new TreeListItemDescriptor("a/b/c") { Segments = ["a", "b", "c"] } }, layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.AreSequenceEqual(["a", "/", "b", "/", "c"], row.LabelPart!.Children.Cast<TextBlock>().Select(block => block.Text));
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.ExpanderPart!.Foreground));
		Assert.AreEqual(Colors.Transparent, ColorOf(row.Background));
		Assert.AreEqual(Colors.Transparent, ColorOf(row.BorderBrush));
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "Dark", Color.FromRgb(0xD4, 0xD4, 0xD4));
		AssertValue(TreeListResourceKeys.TreeListRowElementSecondaryForeground, "Dark", Color.FromRgb(0x8C, 0x8C, 0x8C));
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
#if AVALONIATREELIST
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "HighContrast", Color.FromRgb(0xFF, 0xFF, 0xFF));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelected, "HighContrast", Color.FromRgb(0x1A, 0xEB, 0xFF));
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundSelected, "HighContrast", Color.FromRgb(0x00, 0x00, 0x00));
		AssertValue(TreeListResourceKeys.TreeListViewBackground, "HighContrast", Color.FromRgb(0x00, 0x00, 0x00));
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelectedInactive, "HighContrast", Color.FromRgb(0x66, 0x66, 0x66));
#else
		AssertValue(TreeListResourceKeys.TreeListRowElementForeground, "Classic", SystemColors.WindowTextColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementSecondaryForeground, "Classic", SystemColors.GrayTextColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementBackgroundSelected, "Classic", SystemColors.HighlightColor);
		AssertValue(TreeListResourceKeys.TreeListRowElementForegroundSelected, "Classic", SystemColors.HighlightTextColor);
		AssertValue(TreeListResourceKeys.TreeListViewBackground, "Classic", SystemColors.WindowColor);

		// A selected row without the focus keeps the text color, so its fill is that color, translucent, over the window; the control color equals the window in a black theme.
		ResourceDictionary classic = new() { Source = new Uri("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Classic.xaml") };
		SolidColorBrush inactive = (SolidColorBrush)classic[TreeListResourceKeys.TreeListRowElementBackgroundSelectedInactive];

		Assert.AreEqual(SystemColors.WindowTextColor, inactive.Color);
		Assert.AreEqual(0.45, inactive.Opacity);

		// The text selection of the rename box is the highlight at a strength where the window text still reads on it.
		var selection = (SolidColorBrush)classic[TreeListResourceKeys.TreeListViewEditSelectionBrush];

		Assert.AreEqual(SystemColors.HighlightColor, selection.Color);
		Assert.AreEqual(0.55, selection.Opacity);

		// The warning border reads Highlight, which differs from the error border (WindowText) and from the focus border (HotTrack) in a black and a white theme.
		AssertValue(TreeListResourceKeys.TreeListViewEditBorderBrushError, "Classic", SystemColors.WindowTextColor);
		AssertValue(TreeListResourceKeys.TreeListViewEditBorderBrushWarning, "Classic", SystemColors.HighlightColor);
#endif // AVALONIATREELIST
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		row.Resources[TreeListResourceKeys.TreeListRowElementForeground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(row);

		Assert.AreEqual(Colors.Magenta, ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.ExpanderPart!.Foreground), "Only the overridden key changes.");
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

		row.Bind(row: Item(isSelected: true), layout: s_layout, listHasFocus: true, iconGlyph: string.Empty);

		Assert.IsTrue(row.IsSelected);
		Assert.IsTrue(row.IsSelectionActive);
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), ColorOf(row.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(row.Foreground));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(row.ExpanderPart!.Foreground));

		row.Bind(row: Item(isSelected: true), layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.IsFalse(row.IsSelectionActive);
		Assert.AreEqual(Color.FromRgb(0xE0, 0xE0, 0xE0), ColorOf(row.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: true, iconGlyph: string.Empty);

		Assert.AreEqual(Colors.Transparent, ColorOf(row.Background));
	}

	[TestMethod]
	public void TheFocusedRow_ShowsItsOutlineOnlyWhileTheListHasTheFocus()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item(isFocused: true), layout: s_layout, listHasFocus: true, iconGlyph: string.Empty);

		Assert.IsTrue(row.IsCurrent);
		Assert.AreEqual(Color.FromRgb(0x00, 0x5A, 0x9E), ColorOf(row.BorderBrush));

		row.Bind(row: Item(isFocused: true), layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.AreEqual(Colors.Transparent, ColorOf(row.BorderBrush));
	}

	[TestMethod]
	public void ARowThatIsNoItem_IsMuted_AndAReadOnlyItemIsItalic()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		row.Bind(row: Item() with { Kind = TreeListRowKind.Loading }, layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.IsTrue(row.IsMuted);
		Assert.AreEqual(Color.FromRgb(0x76, 0x76, 0x76), ColorOf(row.Foreground));
		Assert.IsTrue(IsItalic(row));

		row.Bind(row: Item() with { Descriptor = new TreeListItemDescriptor("file.cs") { IsReadOnly = true } }, layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.IsFalse(row.IsMuted);
		Assert.IsTrue(row.IsReadOnly);
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(row.Foreground));
		Assert.IsTrue(IsItalic(row));

		row.Bind(row: Item(), layout: s_layout, listHasFocus: false, iconGlyph: string.Empty);

		Assert.IsFalse(IsItalic(row));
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
#if AVALONIATREELIST
		using ViewTestHost host = new([]);
		TreeListRowElement row = new(host.View);

		using IDisposable scope = TestHost.Realize(row);

		ThemeVariant themeVariant = variant == "HighContrast" ? ThemeVariantResolver.HighContrast : (variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);

		row.TryFindResource(key, themeVariant, out object? value);

		Assert.AreEqual(expected, ColorOf((Brush?)value));
#else
		Uri address = variant == "Dark" ? TreeListResourceKeys.DarkThemeUri : new Uri("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Classic.xaml");

		Assert.AreEqual(expected, ColorOf((Brush?)new ResourceDictionary { Source = address }[key]));
#endif // AVALONIATREELIST
	}

	private static bool IsItalic(TreeListRowElement row)
	{
#if AVALONIATREELIST
		return row.FontStyle == FontStyle.Italic;
#else
		return row.FontStyle == FontStyles.Italic;
#endif // AVALONIATREELIST
	}

	private static Color ColorOf(Brush? brush)
	{
#if AVALONIATREELIST
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIATREELIST
	}
}
