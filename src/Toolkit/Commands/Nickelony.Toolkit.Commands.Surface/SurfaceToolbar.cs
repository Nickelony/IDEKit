namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>A toolbar: a name over a list of commands and separators.</summary>
public sealed class SurfaceToolbar
{
	internal SurfaceToolbar(string name, IReadOnlyList<SurfaceEntry> entries)
	{
		Name = name;
		Entries = entries;
	}

	/// <summary>The name the placements of the commands give the toolbar.</summary>
	public string Name { get; }

	/// <summary>The commands and separators of the toolbar, in the order of their placements, and
	/// the catalog order for the same order.</summary>
	public IReadOnlyList<SurfaceEntry> Entries { get; }

	/// <summary>
	/// Raised after <see cref="IsVisible"/> changed, in the way <see cref="SurfaceEntry.VisibilityChanged"/> is.
	/// </summary>
	public event EventHandler? VisibilityChanged;

	/// <summary>
	/// Whether any command of the toolbar shows, so a toolbar whose commands the context
	/// all does not support is hidden.
	/// </summary>
	/// <remarks>
	/// The emitter hides the toolbar control with it, as a menu hides when it has nothing to show. A host that places
	/// the control itself, such as in a tool bar tray, reads it to hide the band too. It is <see langword="true"/>
	/// until the surface first decides it.
	/// </remarks>
	public bool IsVisible { get; private set; } = true;

	internal bool SetVisible(bool isVisible)
	{
		if (isVisible == IsVisible)
			return false;

		IsVisible = isVisible;

		return true;
	}

	internal void RaiseVisibilityChanged(Action<Exception> reportFault) => SurfaceEntry.Raise(this, VisibilityChanged, reportFault);
}
