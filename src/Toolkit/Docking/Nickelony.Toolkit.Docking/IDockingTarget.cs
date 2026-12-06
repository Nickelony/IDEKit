namespace Nickelony.Toolkit.Docking;

/// <summary>The surface of a docking library that a <see cref="DockingSynchronizer"/> reads and writes.</summary>
/// <remarks>
/// <para>
/// An engine package implements it over its library. It reports a library
/// edit by calling <see cref="DockingSynchronizer.RequestReconcile"/>, and holds that call while a gesture
/// is half done. Both members run on the thread of the library.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IDockingTarget
{
	/// <summary>Reads what the library shows now.</summary>
	/// <returns>
	/// The panes with the strip order of their documents, the splits with their shares, the windows with their bounds,
	/// and the focused pane.
	/// </returns>
	/// <remarks>
	/// A target names the library objects in the <c>Key</c> members and leaves <see cref="DockingPaneSnapshot.Group"/>,
	/// <see cref="DockingTabSnapshot.Tab"/> and <see cref="DockingAreaSnapshot.Area"/> <see langword="null"/>,
	/// because the synchronizer pairs the objects through the <see cref="DockingMap"/>.
	/// It leaves <see cref="DockingSnapshot.ActivePaneKey"/> <see langword="null"/> while a panel has the focus,
	/// and names the pane that last had it in <see cref="DockingSnapshot.LastActivePaneKey"/>.
	/// </remarks>
	DockingSnapshot Capture();

	/// <summary>Makes the library show what the layout wants.</summary>
	/// <param name="wanted">
	/// The layout as a snapshot. An element whose key is <see langword="null"/> has no library object yet.
	/// </param>
	/// <param name="map">The map to bind each object that the call creates to the layout element it stands for.</param>
	/// <remarks>
	/// The call creates, moves and removes library objects, reuses the objects of the keys that stay so that a view
	/// keeps its place and its state, and removes the documents, panes and windows that the snapshot lacks.
	/// The library edits it makes are no proposals, and the synchronizer does not read them as such.
	/// </remarks>
	void Apply(DockingSnapshot wanted, DockingMap map);
}
