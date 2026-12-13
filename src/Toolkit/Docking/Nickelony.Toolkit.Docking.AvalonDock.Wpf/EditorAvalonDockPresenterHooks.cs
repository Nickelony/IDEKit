using System.Windows;
using System.Windows.Media;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// The host's answers that an <see cref="EditorAvalonDockPresenter"/> needs to show a tab as a document of AvalonDock.
/// </summary>
public sealed class EditorAvalonDockPresenterHooks
{
	/// <summary>
	/// Gives the text of the tab of a document, which the presenter reads
	/// again on <see cref="EditorAvalonDockPresenter.Refresh"/>.
	/// </summary>
	/// <remarks>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on
	/// <see cref="EditorAvalonDockPresenter.Refresh"/>.
	/// </remarks>
	public required Func<EditorTab, string> GetTitle { get; init; }

	/// <summary>
	/// Gives the element that a tab shows, which the presenter asks for once, when it makes the document of the tab.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The element stays the same while the document moves between panes and windows.
	/// </para>
	/// <para>
	/// An editor therefore keeps its text and its caret.
	/// </para>
	/// <para>
	/// The presenter calls it on the UI thread, once for each tab.
	/// </para>
	/// </remarks>
	public required Func<EditorTab, UIElement> GetContent { get; init; }

	/// <summary>
	/// Answers whether the document of a tab has unsaved changes, which the tab header marks;
	/// <see langword="null"/> marks none. It should answer as the <c>isDirty</c> of the <see cref="EditorTabCloser"/>
	/// does for the document of the tab, so a marked tab is the one whose close asks.
	/// </summary>
	/// <remarks>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on
	/// <see cref="EditorAvalonDockPresenter.Refresh"/>.
	/// </remarks>
	public Func<EditorTab, bool>? IsDirty { get; init; }

	/// <summary>
	/// Gives the icon of a tab, which the header shows before the title at 16 by 16 device-independent pixels, or
	/// <see langword="null"/> for a tab that shows none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on <c>Refresh</c>, so an
	/// icon that changes with the state of the tab, such as a document that was saved under a new name, shows after the
	/// next <c>Refresh</c>.
	/// </para>
	/// <para>
	/// Answer the same instance for the same state: a bitmap that the host loads once and freezes is shared by every tab
	/// at no cost. The header draws the icon at 16 by 16 device-independent pixels, so a host that supports high DPI
	/// answers a <see cref="DrawingImage"/>, or a bitmap rendered for the current DPI.
	/// </para>
	/// </remarks>
	public Func<EditorTab, ImageSource?>? GetIcon { get; init; }

	/// <summary>
	/// Gives what the tooltip of the tab of a document shows, or <see langword="null"/> for a tab that shows none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on <c>Refresh</c>.
	/// </para>
	/// <para>
	/// A tooltip that changes with the state of the tab shows after the next <c>Refresh</c>.
	/// </para>
	/// <para>
	/// The answer is what the <c>ToolTip</c> property of a WPF element takes, such as a string or a <c>ToolTip</c>.
	/// </para>
	/// <para>
	/// An element that already stands in another tree cannot be shown.
	/// </para>
	/// <para>
	/// Answer <see langword="null"/>, not an empty string, for a tab with no tooltip.
	/// </para>
	/// <para>
	/// The tooltip belongs to the tab as a whole, so the pin and the close button of the header keep their own.
	/// </para>
	/// <para>
	/// A host with documents of the same name in different folders answers the path of the document.
	/// </para>
	/// <para>
	/// With this hook set, the presenter owns the <c>ToolTip</c> of each document tab, whatever its theme sets.
	/// </para>
	/// <para>
	/// Without this hook, the presenter leaves the tooltip of a document and of its tab to the host and the theme.
	/// </para>
	/// </remarks>
	public Func<EditorTab, object?>? GetTooltip { get; init; }

	/// <summary>
	/// Gives the context menu of the header of a tab, or <see langword="null"/> for the menu of AvalonDock.
	/// </summary>
	/// <remarks>
	/// The presenter asks on the UI thread each time the user presses the right button on a header, so a menu may fill
	/// itself when it opens with the commands that suit the tab as it is then.
	/// </remarks>
	public Func<EditorTab, System.Windows.Controls.ContextMenu?>? GetContextMenu { get; init; }

	/// <summary>
	/// Gives the icon of an item of the menu that AvalonDock shows for a panel, which the menu draws before the text
	/// of the item at 16 by 16 device-independent pixels, or <see langword="null"/> for an item that shows none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread, once for each item that the menu of the manager shows,
	/// when the manager gives the presenter a menu, which happens when it loads and when its theme changes,
	/// and on <see cref="EditorAvalonDockPresenter.Refresh"/>. A host that draws its icons for the theme answers
	/// the icon for the current theme and calls <c>Refresh</c> after a switch.
	/// </para>
	/// <para>
	/// The menu keeps its items, their order and their commands. An item that already has an icon
	/// of the theme or of the host keeps it, and an item that no kind names is left alone. Answer the same instance
	/// for the same kind: a bitmap that the host loads once and freezes is shared by every menu at no cost.
	/// </para>
	/// <para>
	/// AvalonDock uses one menu for every panel of the manager, so the icon depends on the kind of the item
	/// and never on the panel. A menu object that a host assigns to several managers is not supported.
	/// </para>
	/// <para>
	/// A kind that the hook answers <see langword="null"/> for shows the default glyph of the kind
	/// while <see cref="EditorAvalonDockPresenterOptions.ShowDefaultPanelMenuIcons"/> is <see langword="true"/>,
	/// and no icon otherwise.
	/// </para>
	/// </remarks>
	public Func<DockedPanelMenuItemKind, ImageSource?>? GetPanelMenuIcon { get; init; }

	/// <summary>
	/// Gives the element that takes the keyboard focus for a tab when the active floating window closes.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter asks on the UI thread, once the layout has settled, for the active tab of the layout.
	/// It asks only when the focus is not in the editor area already.
	/// </para>
	/// <para>
	/// Returning <see langword="null"/> gives the focus to the first element of the tab content that takes it.
	/// </para>
	/// </remarks>
	public Func<EditorTab, IInputElement?>? GetFocusTarget { get; init; }

	/// <summary>
	/// Attaches what the host keeps on its own windows, such as its key dispatch, to a floating window as it opens.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread once for each window, whether the user floated it or a restored layout
	/// brought it back.
	/// </para>
	/// <para>
	/// It disposes the handle it returns when the window closes or the presenter is disposed.
	/// </para>
	/// <para>
	/// Returning <see langword="null"/> attaches nothing.
	/// </para>
	/// <para>
	/// A WinForms host calls <c>ElementHost.EnableModelessKeyboardInterop</c> here, and the docking guide says why.
	/// </para>
	/// </remarks>
	public Func<Window, IDisposable?>? AttachWindow { get; init; }
}
