namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>One entry of a menu or a toolbar: a command, a separator or a submenu.</summary>
/// <remarks>
/// The hierarchy is closed to <see cref="SurfaceCommand"/>, <see cref="SurfaceSeparator"/> and <see cref="SurfaceMenu"/>, so an emitter needs
/// no default branch.
/// </remarks>
public abstract class SurfaceEntry
{
	internal SurfaceEntry() { }
}
