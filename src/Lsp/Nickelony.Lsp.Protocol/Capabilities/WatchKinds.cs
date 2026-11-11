namespace Nickelony.Lsp.Protocol;

/// <summary>Selects the file events that a watcher registered by the server wants to hear about.</summary>
/// <remarks>
/// The values match the protocol's <c>WatchKind</c> flags. A watcher that states no kind wants every kind.
/// </remarks>
[Flags]
public enum WatchKinds
{
	None = 0,

	Create = 1,

	Change = 2,

	Delete = 4,
}
