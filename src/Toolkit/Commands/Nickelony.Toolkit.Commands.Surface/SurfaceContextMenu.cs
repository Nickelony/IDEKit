namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>
/// A context menu built from a list of commands, with the state of each command kept current until the menu
/// is disposed.
/// </summary>
/// <remarks>
/// The surface refreshes the commands of an open context menu together with the others. A host that opens a menu
/// for each request disposes it when the menu closes, so the surface stops following it.
/// </remarks>
public sealed class SurfaceContextMenu : IDisposable
{
	private readonly Action<SurfaceContextMenu> _release;

	private bool _isDisposed;

	internal SurfaceContextMenu(IReadOnlyList<SurfaceEntry> entries, IReadOnlyList<SurfaceCommand> commands, Action<SurfaceContextMenu> release)
	{
		Entries = entries;
		Commands = commands;

		_release = release;
	}

	/// <summary>The commands, separators and submenus of the menu, in the order the host listed them.</summary>
	public IReadOnlyList<SurfaceEntry> Entries { get; }

	internal IReadOnlyList<SurfaceCommand> Commands { get; }

	/// <summary>Stops the surface from refreshing the commands of the menu.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_release(this);
	}
}
