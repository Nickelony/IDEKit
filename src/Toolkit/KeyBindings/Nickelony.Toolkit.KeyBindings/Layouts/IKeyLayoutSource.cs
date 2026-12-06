namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Supplies the keyboard layout that is active now, so a stroke by position resolves to the key the user finds
/// at its place.
/// </summary>
/// <remarks>
/// <para>
/// The package holds no table of layouts, because a table would go stale and a source that reads
/// the real layout cannot. A host supplies a source, which reads the layout from the operating system or the toolkit,
/// and <c>KeyBindingServiceOptions.LayoutSource</c> hands it to the service.
/// </para>
/// <para>
/// A source never throws: a query that fails answers the layout it had, or <see cref="KeyLayout.UsQwerty"/>,
/// so a dispatch and a validation never fail for the layout. <see cref="Changed"/> may be raised on any thread.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IKeyLayoutSource
{
	/// <summary>The layout that is active now.</summary>
	KeyLayout Current { get; }

	/// <summary>Raised after the active layout changed, so a reader asks <see cref="Current"/> again.</summary>
	event EventHandler? Changed;
}
