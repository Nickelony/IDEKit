using Avalonia.Controls;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Dock.Avalonia;

/// <summary>
/// The host's answers that a <see cref="EditorDockPresenter"/> needs to show a tab as a document of the dock.
/// </summary>
public sealed class EditorDockPresenterHooks
{
	/// <summary>
	/// Gives the text of the tab of a document, which the presenter reads
	/// again on <see cref="EditorDockPresenter.Refresh"/>.
	/// </summary>
	/// <remarks>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on
	/// <see cref="EditorDockPresenter.Refresh"/>.
	/// </remarks>
	public required Func<EditorTab, string> GetTitle { get; init; }

	/// <summary>
	/// Gives the control that a tab shows, which the presenter asks for once, when the dock first shows the tab.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The control stays the same while the document moves between panes and windows.
	/// </para>
	/// <para>
	/// An editor therefore keeps its text and its caret.
	/// </para>
	/// <para>
	/// The presenter calls it on the UI thread, once for each tab.
	/// </para>
	/// </remarks>
	public required Func<EditorTab, Control> GetContent { get; init; }

	/// <summary>
	/// Answers whether the document of a tab has unsaved changes, which the dock marks in the tab;
	/// <see langword="null"/> marks none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The presenter calls it on the UI thread, each time it applies the layout to a tab and on Refresh.
	/// </para>
	/// <para>
	/// It should answer as the <c>isDirty</c> of the <see cref="EditorTabCloser"/> does for the document of the tab, so a
	/// marked tab is the one whose close asks. A host that wants no marker leaves it <see langword="null"/>.
	/// </para>
	/// </remarks>
	public Func<EditorTab, bool>? IsDirty { get; init; }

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
	/// </remarks>
	public Func<Window, IDisposable?>? AttachWindow { get; init; }
}
