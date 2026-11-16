namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Carries the session that opened on a <see cref="CommandMcpServer"/>.</summary>
public sealed class AgentConnectedEventArgs : EventArgs
{
	/// <param name="sessionId">The number of the session.</param>
	public AgentConnectedEventArgs(long sessionId) => SessionId = sessionId;

	/// <summary>
	/// The number of the session, which <see cref="AgentDisconnectedEventArgs.SessionId"/> repeats
	/// when the session ends.
	/// </summary>
	/// <remarks>
	/// The server numbers its sessions from 1 in the order the agents connect, so a host tells the agents apart
	/// that are attached at once.
	/// </remarks>
	public long SessionId { get; }
}
