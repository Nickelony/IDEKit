namespace Nickelony.Lsp.Client;

/// <summary>Carries the feature that a server asked the client to request again.</summary>
public sealed class ServerRefreshRequestedEventArgs : EventArgs
{
	/// <param name="kind">The feature the server asked about.</param>
	public ServerRefreshRequestedEventArgs(ServerRefreshKind kind) => Kind = kind;

	/// <summary>The feature the server asked about.</summary>
	public ServerRefreshKind Kind { get; }
}
