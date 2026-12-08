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

	/// <summary>
	/// The text that the pin of a pinned tab shows as its tooltip and gives as its accessible name; the default is
	/// "Unpin", and <see langword="null"/> gives the pin neither.
	/// </summary>
	/// <remarks>
	/// A host that shows another language assigns its own text here.
	/// </remarks>
	public string? UnpinLabel { get; init; } = "Unpin";

	/// <summary>
	/// The text that the close button of a tab shows as its tooltip and gives as its accessible name; defaults to the
	/// "Close" that AvalonDock localizes, and <see langword="null"/> gives the button neither.
	/// </summary>
	/// <remarks>
	/// The default follows the UI culture of the application, as the close button of AvalonDock does. A host that wants
	/// another text assigns its own here.
	/// </remarks>
	public string? CloseLabel { get; init; } = global::AvalonDock.Properties.Resources.Document_Close;
}
