namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Carries the session that ended on a <see cref="CommandMcpServer"/>.</summary>
public sealed class AgentDisconnectedEventArgs : EventArgs
{
	/// <param name="sessionId">The number of the session.</param>
	public AgentDisconnectedEventArgs(long sessionId) => SessionId = sessionId;

	/// <summary>
	/// The number of the session, which <see cref="AgentConnectedEventArgs.SessionId"/> gave when the session opened.
	/// </summary>
	public long SessionId { get; }
}
