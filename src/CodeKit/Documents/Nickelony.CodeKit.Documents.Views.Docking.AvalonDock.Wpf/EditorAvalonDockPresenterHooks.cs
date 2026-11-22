using System.Windows;
using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf;

/// <summary>
/// The host's answers that an <see cref="EditorAvalonDockPresenter"/> needs to show a tab as a document of AvalonDock.
/// </summary>
public sealed class EditorAvalonDockPresenterHooks
{
	/// <summary>
	/// Gives the text of the tab of a document, which the presenter reads
	/// again on <see cref="EditorAvalonDockPresenter.Refresh"/>.
	/// </summary>
	public required Func<EditorTab, string> TitleOf { get; init; }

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
	/// </remarks>
	public required Func<EditorTab, UIElement> ContentOf { get; init; }

	/// <summary>
	/// Tells whether the document of a tab has unsaved changes, which the tab header marks;
	/// <see langword="null"/> marks none.
	/// </summary>
	public Func<EditorTab, bool>? IsModifiedOf { get; init; }

	/// <summary>
	/// Gives the context menu of the header of a tab, or <see langword="null"/> for the menu of AvalonDock.
	/// </summary>
	/// <remarks>
	/// The presenter asks each time the user presses the right button on a header, so a menu may fill
	/// itself when it opens with the commands that suit the tab as it is then.
	/// </remarks>
	public Func<EditorTab, System.Windows.Controls.ContextMenu?>? ContextMenuOf { get; init; }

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
	public Func<EditorTab, IInputElement?>? FocusTargetOf { get; init; }

	/// <summary>
	/// Attaches what the host keeps on its own windows, such as its key dispatch, to a floating window as it opens.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread once for each window.
	/// </para>
	/// <para>
	/// It disposes the handle it returns when the window closes or the presenter is disposed.
	/// </para>
	/// <para>
	/// Returning <see langword="null"/> attaches nothing.
	/// </para>
	/// <para>
	/// A WinForms host calls <c>EnableModelessKeyboardInterop</c> of its <c>ElementHost</c>
	/// for the window here, because the message loop of WinForms does not pump the keyboard of a modeless WPF window.
	/// </para>
	/// </remarks>
	public Func<Window, IDisposable?>? AttachWindow { get; init; }
}
