using Avalonia.Controls;
using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

/// <summary>
/// The host's answers that a <see cref="EditorDockPresenter"/> needs to show a tab as a document of the dock.
/// </summary>
public sealed class EditorDockPresenterHooks
{
	/// <summary>
	/// Gives the text of the tab of a document, which the presenter reads
	/// again on <see cref="EditorDockPresenter.Refresh"/>.
	/// </summary>
	public required Func<EditorTab, string> TitleOf { get; init; }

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
	/// </remarks>
	public required Func<EditorTab, Control> ContentOf { get; init; }

	/// <summary>
	/// Tells whether the document of a tab has unsaved changes, which the dock marks in the tab;
	/// <see langword="null"/> marks none.
	/// </summary>
	public Func<EditorTab, bool>? IsModifiedOf { get; init; }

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
