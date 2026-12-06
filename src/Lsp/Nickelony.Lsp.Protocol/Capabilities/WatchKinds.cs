namespace Nickelony.Lsp.Protocol;

/// <summary>Selects the file events that a watcher registered by the server wants to hear about.</summary>
/// <remarks>
/// The values match the protocol's <c>WatchKind</c> flags. A watcher that states no kind wants <see cref="All"/>.
/// The flags can grow as a later protocol version adds an event, which a read keeps as its bit and the provider never
/// matches, so a host that tests the flags ignores a bit it does not know.
/// </remarks>
[Flags]
public enum WatchKinds
{
	/// <summary>No event; the protocol defines no such flag, and the library drops a watcher with this kind.</summary>
	None = 0,

	/// <summary>The watcher wants to hear about created files; the wire value is <c>1</c>.</summary>
	Create = 1,

	/// <summary>The watcher wants to hear about changed files; the wire value is <c>2</c>.</summary>
	Change = 2,

	/// <summary>The watcher wants to hear about deleted files; the wire value is <c>4</c>.</summary>
	Delete = 4,

	/// <summary>
	/// Every event, which the protocol defines as the kind of a watcher that states none; the wire value is <c>7</c>.
	/// </summary>
	All = Create | Change | Delete,
}
