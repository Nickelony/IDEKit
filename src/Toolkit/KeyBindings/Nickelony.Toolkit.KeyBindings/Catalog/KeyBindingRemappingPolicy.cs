namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Controls which users may change a command's key bindings.</summary>
/// <remarks>
/// The enum can grow as a command gains another degree of host control, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum KeyBindingRemappingPolicy
{
	/// <summary>Users may rebind the command; validation accepts proposed binding sets.</summary>
	Remappable,

	/// <summary>
	/// Only the host controls the command's bindings: validation rejects proposed binding sets,
	/// but loaded overrides are honored, so the host supplies the binding through persisted settings.
	/// </summary>
	HostManaged,

	/// <summary>
	/// The command is reserved by the host: validation rejects proposed binding sets and every loaded override
	/// is ignored in favor of the catalog defaults.
	/// </summary>
	HostReserved,
}
