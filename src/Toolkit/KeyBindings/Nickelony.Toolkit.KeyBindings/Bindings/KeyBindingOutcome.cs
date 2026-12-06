namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Classifies what a key binding validation or mutation operation did.</summary>
/// <remarks>
/// A mutation reports the outcome of the binding set it produces, not only of the set it was asked to store:
/// a <see cref="Conflict"/> or <see cref="PrefixConflict"/> can describe a binding another command keeps, or regains,
/// when the operation removes or restores an entry.
/// The enum can grow as the service learns another way for a validation or a mutation to end, so a host that switches
/// over it keeps a default branch.
/// </remarks>
public enum KeyBindingOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The proposed binding set is valid, or the requested change was applied.</summary>
	Succeeded = 1,

	/// <summary>The command is not present in the catalog.</summary>
	UnknownCommand = 2,

	/// <summary>The command is <see cref="KeyBindingRemappingPolicy.HostManaged"/>.</summary>
	HostManagedCommand = 3,

	/// <summary>The command is <see cref="KeyBindingRemappingPolicy.HostReserved"/>.</summary>
	HostReservedCommand = 4,

	/// <summary>The proposed binding set contains the same key chord more than once.</summary>
	DuplicateInCommand = 5,

	/// <summary>A chord is already assigned to another command, and the operation cannot take it over.</summary>
	/// <remarks>
	/// This covers a refused request, a non-remappable owner, a preserved entry, and a restoring default
	/// that would collide with a binding another command holds.
	/// </remarks>
	Conflict = 6,

	/// <summary>
	/// A chord stands in a strict prefix relationship with another co-active bound chord, in either direction,
	/// so the longer chord could never dispatch.
	/// </summary>
	/// <remarks>
	/// <see cref="KeyBindingConflictPolicy.Replace"/> does not resolve this: the relationship is a declaration error
	/// rather than a competing claim.
	/// </remarks>
	PrefixConflict = 7,

	/// <summary>The overrides store rejected the snapshot; no runtime state was changed.</summary>
	PersistenceFailed = 8,

	/// <summary>The caller canceled the operation before it changed any state.</summary>
	Canceled = 9,

	/// <summary>
	/// The overrides that a reload read cannot be applied, or the store could not read its document; no runtime state
	/// was changed.
	/// </summary>
	/// <remarks>
	/// Examples are a schema version other than <see cref="KeyBindingOverrides.CurrentVersion"/> and two commands
	/// on one chord. The service logs the reason once as a warning.
	/// </remarks>
	InvalidOverrides = 10,
}
