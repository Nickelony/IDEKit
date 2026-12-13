using System.Windows;
using AvalonDock;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// The resource keys of the tab strip, the tabs and the menu button of a document pane, the glyphs of the menu
/// of a panel, and the addresses of the theme files.
/// </summary>
/// <remarks>
/// <para>
/// A key is a <see cref="ComponentResourceKey"/>, and each property is named exactly as its key string. A theme file
/// and the code both refer to a key through this class, so a host overrides one without spelling it. The keys style
/// the parts that this package ships. The title bars of the panels, the drop overlays, the frames of the floating
/// windows and the menus of AvalonDock stay with <see cref="DockingManager.Theme"/>, apart from the glyphs
/// that the presenter can add before the items of the menu of a panel.
/// </para>
/// </remarks>
public static class EditorAvalonDockResourceKeys
{
	/// <summary>The background of the strip that holds the tabs of a document pane.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabStripBackground { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabStripBackground));

	/// <summary>The background of a tab that is neither selected nor under the pointer.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabBackground { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBackground));

	/// <summary>The background of an unselected tab while the pointer is over it.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabBackgroundHover { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBackgroundHover));

	/// <summary>
	/// The background of the selected tab, which joins the content below it; a host that wants the tab to take
	/// the background of the editor sets it to the brush of <c>EditorSurfaceBackground</c>.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabBackgroundSelected { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBackgroundSelected));

	/// <summary>The color of the title of a tab that is neither selected nor under the pointer.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabForeground { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabForeground));

	/// <summary>The color of the title of an unselected tab while the pointer is over it.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabForegroundHover { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabForegroundHover));

	/// <summary>The color of the title of the selected tab.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabForegroundSelected { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabForegroundSelected));

	/// <summary>The border brush of a tab that is neither selected nor under the pointer.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabBorderBrush { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBorderBrush));

	/// <summary>The border brush of an unselected tab while the pointer is over it.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabBorderBrushHover { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBorderBrushHover));

	/// <summary>The border brush of the selected tab.</summary>
	public static ResourceKey EditorAvalonDockPresenterTabBorderBrushSelected { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabBorderBrushSelected));

	/// <summary>
	/// The inset of the tabs from the left edge of the strip, as a <c>Thickness</c>; defaults to <c>0</c>, so the first
	/// tab touches the edge.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabStripPadding { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabStripPadding));

	/// <summary>
	/// The padding inside a tab, between its edge and its icon, title and the slot at its end, as a <c>Thickness</c>;
	/// defaults to <c>12,0,8,0</c>.
	/// </summary>
	/// <remarks>
	/// The padding is the same in every state of the tab, so the title stays where it is when the tab is selected,
	/// under the pointer, unsaved or pinned. A change of the key reaches the open tabs.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterTabPadding { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabPadding));

	/// <summary>
	/// The margin around a tab, as a <c>Thickness</c>; defaults to <c>0</c>, so the tabs touch each other and the edges
	/// of the strip.
	/// </summary>
	/// <remarks>
	/// The margin is the same in every state of the tab. A change of the key reaches the open tabs.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterTabMargin { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabMargin));

	/// <summary>
	/// The glyph of the close button of a tab, as a <c>Geometry</c> drawn in the 16 by 16 slot at the end of the tab
	/// and stroked in the color of the title; defaults to an X.
	/// </summary>
	/// <remarks>
	/// A host that restyles its icons defines the key as the geometry it wants, and a change reaches the open tabs. The
	/// close button belongs to the adapter, so the theme of the library gives it no glyph.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterTabCloseGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabCloseGeometry));

	/// <summary>
	/// The background of the close button and of the pin of a tab while the pointer is over the button, drawn with a
	/// small corner radius; defaults to a subtle translucent tint.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabCloseBackgroundHover { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabCloseBackgroundHover));

	/// <summary>
	/// The background of the close button and of the pin of a tab while the button is pressed; defaults to a stronger
	/// translucent tint than the hover.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabCloseBackgroundPressed { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabCloseBackgroundPressed));

	/// <summary>
	/// The brush of the accent stripe along the top edge of the selected tab, while the group of the tab
	/// holds the active document, which shows only while <see cref="EditorAvalonDockPresenterTabAccentThickness"/>
	/// is above zero.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabAccentBrush { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabAccentBrush));

	/// <summary>
	/// The brush of the accent stripe of the selected tab while its group does not hold the active document,
	/// which a host dims to show where the focus is not.
	/// </summary>
	/// <remarks>
	/// Only one document is active in a manager, so the selected tab of every other group and of every floating window
	/// takes this brush, and so does every group while a tool window has the focus.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterTabAccentBrushInactive { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabAccentBrushInactive));

	/// <summary>
	/// The height of the accent stripe, as a <c>double</c> in device-independent pixels; defaults to <c>0</c>, so a tab
	/// draws no stripe until a host sets it, for example to <c>2</c>.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterTabAccentThickness { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterTabAccentThickness));

	/// <summary>The background behind the arrow of the button that lists the tabs of a pane.</summary>
	public static ResourceKey EditorAvalonDockPresenterMenuButtonBackground { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterMenuButtonBackground));

	/// <summary>The color of the arrow of the button that lists the tabs of a pane.</summary>
	public static ResourceKey EditorAvalonDockPresenterMenuButtonForeground { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterMenuButtonForeground));

	/// <summary>
	/// The style of the button that lists the tabs of a pane, as a <c>Style</c> for a toggle button; defaults to the style of
	/// the toggle button of a tool bar, which is the style the button had before the key existed.
	/// </summary>
	/// <remarks>
	/// A host that restyles its buttons defines the key as the style it wants, and a change reaches the open panes. The
	/// arrow of the button takes its colors from the two keys before it.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterMenuButtonStyle { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterMenuButtonStyle));

	/// <summary>
	/// The glyph before the Float item of the menu of a panel, as a <c>Geometry</c> drawn in a 16 by 16 box and stroked
	/// in the color of the text of the item; defaults to a window that lifts off another one.
	/// </summary>
	/// <remarks>
	/// The glyphs of the menu show only while <see cref="EditorAvalonDockPresenterOptions.ShowDefaultPanelMenuIcons"/>
	/// is <see langword="true"/> and the host gives the item no icon. A change of a key reaches the open menu.
	/// </remarks>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuFloatGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuFloatGeometry));

	/// <summary>
	/// The glyph before the Window item of the menu of a panel, as a <c>Geometry</c>; defaults to a window
	/// with an arrow that leaves it.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuDetachToWindowGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuDetachToWindowGeometry));

	/// <summary>
	/// The glyph before the Dock item of the menu of a panel, as a <c>Geometry</c>; defaults to a frame with a pane
	/// that stands in its left part.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuDockGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuDockGeometry));

	/// <summary>
	/// The glyph before the Dock as Tabbed Document item of the menu of a panel, as a <c>Geometry</c>;
	/// defaults to a window with two tabs.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuDockAsDocumentGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuDockAsDocumentGeometry));

	/// <summary>
	/// The glyph before the Auto Hide item of the menu of a panel, as a <c>Geometry</c>; defaults to a pin on its side.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuAutoHideGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuAutoHideGeometry));

	/// <summary>
	/// The glyph before the Close item of the menu of a panel, as a <c>Geometry</c>; defaults to an X.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuCloseGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuCloseGeometry));

	/// <summary>
	/// The glyph before the Hide item of the menu of a panel, as a <c>Geometry</c>; defaults to an eye with a slash.
	/// </summary>
	public static ResourceKey EditorAvalonDockPresenterPanelMenuHideGeometry { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterPanelMenuHideGeometry));

	/// <summary>The color of the text of a disabled pane and of a disabled tab.</summary>
	public static ResourceKey EditorAvalonDockPresenterForegroundDisabled { get; } =
		Create(typeof(EditorAvalonDockPresenter), nameof(EditorAvalonDockPresenterForegroundDisabled));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri =>
		new("pack://application:,,,/Nickelony.Toolkit.Docking.AvalonDock.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri =>
		new("pack://application:,,,/Nickelony.Toolkit.Docking.AvalonDock.Wpf;component/Themes/Dark.xaml");

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

		return new ComponentResourceKey(owner, id);
	}
}
