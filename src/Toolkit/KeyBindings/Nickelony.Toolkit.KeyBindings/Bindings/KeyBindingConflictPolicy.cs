namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Controls how <see cref="IKeyBindingService.ApplyAsync"/> and <see cref="IKeyBindingService.Validate"/> treat key
/// chords that are currently assigned to other commands.
/// </summary>
/// <remarks>
/// The enum can grow as the service learns another way to treat a conflict, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum KeyBindingConflictPolicy
{
	/// <summary>
	/// Reject the proposed set with <see cref="KeyBindingOutcome.Conflict"/> when it collides with another command.
	/// </summary>
	Reject,

	/// <summary>
	/// Let the proposed set take precedence over remappable commands: a conflicting catalog
	/// default stays stored but is shadowed when the proposal spells every conflicting chord of that owner
	/// as the owner does, and a conflicting binding is removed from the other command's override entry.
	/// </summary>
	/// <remarks>
	/// A catalog default that collides with the proposal only through the keyboard layout, such as <c>Ctrl+W</c>
	/// against <c>Ctrl+[Z]</c>, is no shadow: its owner gets an override entry without its conflicting chords, so a
	/// later <see cref="IKeyBindingService.ResetAsync"/> of the proposing command does not give them back. A conflict
	/// with a non-remappable command, and any prefix relationship, is still rejected
	/// (<see cref="KeyBindingOutcome.PrefixConflict"/> for the latter).
	/// </remarks>
	Replace,
}
