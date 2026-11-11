namespace Nickelony.Lsp.Client;

/// <summary>Carries the feature that a server asked the client to request again.</summary>
public sealed class ServerRefreshRequestedEventArgs : EventArgs
{
	/// <param name="kind">The one feature the server asked about.</param>
	public ServerRefreshRequestedEventArgs(ServerRefreshKinds kind) => Kind = kind;

	/// <summary>The one feature the server asked about, never a combination of features.</summary>
	public ServerRefreshKinds Kind { get; }
}
