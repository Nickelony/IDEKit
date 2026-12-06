namespace Nickelony.Toolkit.AsyncCoordination.Threading;

/// <summary>Identifies the priority at which a neutral UI dispatch callback is queued.</summary>
/// <remarks>
/// The set is the intersection of the priorities that the supported toolkits define; an adapter maps
/// each member to the closest priority its toolkit's dispatcher defines, so the exact numeric value is not part
/// of the contract. From the highest to the lowest priority the order is <see cref="Normal"/>, <see cref="Render"/>,
/// <see cref="Background"/> and <see cref="ContextIdle"/>, which is not the order of the values: a dispatcher runs
/// queued work of a higher priority first. A dispatcher with a single queue ignores the priority. The enum can grow as the
/// toolkits share another priority level, so a host that switches over it keeps a default branch.
/// </remarks>
public enum UiDispatcherPriority
{
	/// <summary>Runs after input work and before ContextIdle work queued at the same time.</summary>
	Background,

	/// <summary>Runs after input and layout but before the dispatcher goes idle.</summary>
	ContextIdle,

	/// <summary>Runs before work of every other priority queued at the same time.</summary>
	Normal,

	/// <summary>Runs at the layout and rendering level, in the order the work was queued.</summary>
	Render,
}
