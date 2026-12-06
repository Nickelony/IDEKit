namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Names the group of claims that a resolver answers about: those of the active context, or the always-active ones.
/// </summary>
/// <remarks>
/// A dispatcher probes the tiers in order, the context first, so a binding of the active context beats an always-active
/// binding of the other kind of stroke, as it beats one of its own kind.
/// The set is closed because a binding is claimed by the active context or is active in every context, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum KeyBindingTier
{
	/// <summary>The claims of the active context; no claim at all when there is no active context.</summary>
	Context = 0,

	/// <summary>The claims of the always-active context.</summary>
	AlwaysActive = 1,
}
