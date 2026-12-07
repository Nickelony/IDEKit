#if AVALONIA
using ResourceKey = string;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the tree list theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it.
/// </remarks>
public static class TreeListResourceKeys
{
	/// <summary>The background of the list.</summary>
	public static ResourceKey TreeListViewBackground { get; } = Create(typeof(TreeListView), nameof(TreeListViewBackground));

	/// <summary>The border brush of the frame of the list.</summary>
	public static ResourceKey TreeListViewBorderBrush { get; } = Create(typeof(TreeListView), nameof(TreeListViewBorderBrush));

	/// <summary>The border thickness of the frame of the list, as a <c>Thickness</c>.</summary>
	public static ResourceKey TreeListViewBorderThickness { get; } = Create(typeof(TreeListView), nameof(TreeListViewBorderThickness));

	/// <summary>The background of the rename box, its message and the filter box.</summary>
	public static ResourceKey TreeListViewEditBackground { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditBackground));

	/// <summary>The text of the rename box and the filter box.</summary>
	public static ResourceKey TreeListViewEditForeground { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditForeground));

	/// <summary>
	/// The text of the selected part of the rename box and the filter box; not defined by default, so the selected text
	/// keeps its own color, as it did before the key existed.
	/// </summary>
	/// <remarks>
	/// Avalonia draws the selected text in this color, so a host that maps an opaque selection color sets it to a color that
	/// reads on that selection. WPF draws the selection over the text by default and then ignores this key, which it honors
	/// only in an application that sets the switch <c>Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering</c>
	/// to <see langword="false"/>. So in WPF the selection has to be translucent: <c>TreeListViewEditSelectionBrush</c> sets the
	/// fill and <c>TreeListViewEditSelectionOpacity</c> its opacity.
	/// </remarks>
	public static ResourceKey TreeListViewEditSelectionForeground { get; } =
		Create(typeof(TreeListView), nameof(TreeListViewEditSelectionForeground));

	/// <summary>The outline of the rename box and the filter box while they show no issue.</summary>
	public static ResourceKey TreeListViewEditBorderBrush { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditBorderBrush));

	/// <summary>
	/// The outline of the rename box while its name has an error, and of the filter box while no row matches.
	/// </summary>
	public static ResourceKey TreeListViewEditBorderBrushError { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditBorderBrushError));

	/// <summary>The outline of the rename box while its name has a warning.</summary>
	public static ResourceKey TreeListViewEditBorderBrushWarning { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditBorderBrushWarning));

	/// <summary>The text and the outline of the message below the rename box while its name has an error.</summary>
	public static ResourceKey TreeListViewEditMessageForegroundError { get; } =
		Create(typeof(TreeListView), nameof(TreeListViewEditMessageForegroundError));

	/// <summary>The text and the outline of the message below the rename box while its name has a warning.</summary>
	public static ResourceKey TreeListViewEditMessageForegroundWarning { get; } =
		Create(typeof(TreeListView), nameof(TreeListViewEditMessageForegroundWarning));

	/// <summary>The background of a row that is not selected.</summary>
	public static ResourceKey TreeListRowElementBackground { get; } = Create(typeof(TreeListRowElement), nameof(TreeListRowElementBackground));

	/// <summary>
	/// The brush painted over a row that is not selected while the pointer is over it; defaults to transparent, so a row
	/// shows no hover until a host sets the key.
	/// </summary>
	/// <remarks>
	/// The brush goes over the background of the row, so a translucent brush tints the row and a host that sets
	/// <see cref="TreeListRowElementBackground"/> keeps that background under it. A selected row shows no hover.
	/// </remarks>
	public static ResourceKey TreeListRowElementBackgroundHover { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementBackgroundHover));

	/// <summary>The text of a row.</summary>
	public static ResourceKey TreeListRowElementForeground { get; } = Create(typeof(TreeListRowElement), nameof(TreeListRowElementForeground));

	/// <summary>The text of a loading row and a message, and the expander of every row.</summary>
	public static ResourceKey TreeListRowElementMutedForeground { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementMutedForeground));

	/// <summary>
	/// The text of a row whose decoration is dimmed, which is a row that a filter marks instead of hiding it.
	/// </summary>
	public static ResourceKey TreeListRowElementForegroundDimmed { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementForegroundDimmed));

	/// <summary>The outline of a row that is not the current one.</summary>
	public static ResourceKey TreeListRowElementBorderBrush { get; } = Create(typeof(TreeListRowElement), nameof(TreeListRowElementBorderBrush));

	/// <summary>The thickness of the outline of a row, as a <c>Thickness</c>.</summary>
	public static ResourceKey TreeListRowElementBorderThickness { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementBorderThickness));

	/// <summary>
	/// The geometry of the chevron that expands a row, as a <c>Geometry</c> drawn in a box of 8 by 8; defaults to a chevron
	/// that points right (<c>M 2,1 L 6,4 L 2,7</c>), which an expanded row turns a quarter around the center of the box so that
	/// it points down.
	/// </summary>
	/// <remarks>
	/// The row draws the geometry in a box of 8 by 8 that it centers in its place, strokes it 1.4 wide with round caps and joins
	/// in the foreground of the expander, and turns the box around its center (4,4). A geometry that is centered at 4,4, as the
	/// default is and as the <c>ChevronRight</c> of the DarkUI themes is, stays centered in both states. A geometry that does
	/// not fit the box needs a retemplated row, and one that is wider than the place needs
	/// <see cref="TreeListRowElementExpanderFontSize"/> to widen the place.
	/// </remarks>
	public static ResourceKey TreeListRowElementExpanderGeometry { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementExpanderGeometry));

	/// <summary>
	/// The size of the place of the chevron that expands a row, as a <c>double</c> in device-independent pixels;
	/// not set by default, so the place takes the font size of the list, which its rows inherit.
	/// </summary>
	/// <remarks>
	/// The place of the chevron is 16 wide and grows to the size that this key sets, so a larger geometry
	/// is not clipped, and the hit area, the drop line and the rename box move with it. The name is the one that the key had when
	/// the row drew a text triangle. A host reads the key from the resources of the list or of the application.
	/// </remarks>
	public static ResourceKey TreeListRowElementExpanderFontSize { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementExpanderFontSize));

	/// <summary>
	/// The font style of the text of a read-only row, as a <c>FontStyle</c>; defaults to italic, and a host that marks
	/// rows read-only without wanting them slanted sets it to normal.
	/// </summary>
	public static ResourceKey TreeListRowElementReadOnlyFontStyle { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementReadOnlyFontStyle));

	/// <summary>The background of a selected row while the list has the keyboard focus.</summary>
	public static ResourceKey TreeListRowElementBackgroundSelected { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementBackgroundSelected));

	/// <summary>The background of a selected row while the list has no keyboard focus.</summary>
	public static ResourceKey TreeListRowElementBackgroundSelectedInactive { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementBackgroundSelectedInactive));

	/// <summary>The text of a selected row while the list has the keyboard focus.</summary>
	public static ResourceKey TreeListRowElementForegroundSelected { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementForegroundSelected));

	/// <summary>The outline of the current row while the list has the keyboard focus.</summary>
	public static ResourceKey TreeListRowElementBorderBrushCurrent { get; } =
		Create(typeof(TreeListRowElement), nameof(TreeListRowElementBorderBrushCurrent));

#if AVALONIA
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.Toolkit.TreeList.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The fill of the selected text of the rename box and the filter box, a translucent tint so that the text color
	/// reads on it.
	/// </summary>
	/// <remarks>
	/// The Avalonia text box draws its own selection from the Fluent accent, so only WPF has this key.
	/// </remarks>
	public static ResourceKey TreeListViewEditSelectionBrush { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditSelectionBrush));

	/// <summary>
	/// The opacity of the selection fill of the rename box and the filter box, as a <c>double</c> between 0 and 1; defaults to 1,
	/// because the default themes put the translucency in the brush.
	/// </summary>
	/// <remarks>
	/// WPF draws the selection over the text, so a host that maps an opaque selection color sets about 0.4 here, or a
	/// translucent brush to <see cref="TreeListViewEditSelectionBrush"/>, and the text shows through. The Avalonia text box
	/// draws its own selection, so only WPF has this key.
	/// </remarks>
	public static ResourceKey TreeListViewEditSelectionOpacity { get; } = Create(typeof(TreeListView), nameof(TreeListViewEditSelectionOpacity));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.Toolkit.TreeList.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIA

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIA
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIA
	}
}
