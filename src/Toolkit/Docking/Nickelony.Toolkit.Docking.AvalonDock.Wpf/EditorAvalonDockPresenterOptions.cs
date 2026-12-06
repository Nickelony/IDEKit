namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Carries the choices of an <see cref="EditorAvalonDockPresenter"/> that shape the frame of the panels around the
/// editor area.
/// </summary>
/// <remarks>
/// <para>
/// A host passes <c>new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true }</c>, or nothing for
/// <see cref="Default"/>. The presenter reads an option when it places a panel.
/// </para>
/// <para>
/// A layout that <see cref="EditorAvalonDockPresenter.RestorePanels(string)"/> loads keeps the frame it was saved with,
/// and a panel that the saved text lacks stands in that frame, whichever frame it is. An option decides where a panel
/// stands only while the layout has no bottom frame yet.
/// </para>
/// </remarks>
public sealed record EditorAvalonDockPresenterOptions
{
	/// <summary>The options with the default of every option.</summary>
	public static EditorAvalonDockPresenterOptions Default { get; } = new();

	/// <summary>
	/// Whether the panels on the bottom edge run under the panels on the left and the right edge, which is the frame
	/// of most IDEs, or stand only under the editor area; the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// With <see langword="false"/> the frame is a row: the left panes, a column of the editor area above the bottom
	/// pane, and the right panes. With <see langword="true"/> the frame is a column: a row of the left panes, the editor
	/// area and the right panes, above the bottom pane, so the bottom pane takes the whole width.
	/// </para>
	/// <para>
	/// The frame is made when the first panel on the bottom edge is added, and it is the one that
	/// <see cref="EditorAvalonDockPresenter.CapturePanels"/> writes.
	/// </para>
	/// </remarks>
	public bool SpanBottomFullWidth { get; init; }
}
