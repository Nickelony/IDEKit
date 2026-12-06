namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// The host's answer to a <see cref="CommandMcpApprovalRequest"/>: whether the agent may run the command,
/// and for how long.
/// </summary>
/// <remarks>
/// The default value is <see cref="Deny"/>, so an answer that nothing set never allows a run.
/// A value that is none of the members counts as a failure of the callback: the run is refused and the question
/// is asked again on the next call.
/// The enum can grow as the bridge learns another span for an approval, and an existing value keeps its meaning.
/// </remarks>
public enum CommandMcpApprovalDecision
{
	/// <summary>
	/// The agent may not run the command, and the bridge answers <c>Refused</c> and holds the question
	/// back for the refusal cooldown.
	/// </summary>
	Deny = 0,

	/// <summary>
	/// The agent may run the command for the calls that waited for this question with the arguments the request shows.
	/// </summary>
	/// <remarks>
	/// The next call asks again. A call with other arguments that waited for the question is asked for itself.
	/// </remarks>
	AllowOnce = 1,

	/// <summary>
	/// The agent may run the command for the rest of the session, whatever the arguments of a later call.
	/// </summary>
	AllowForSession = 2,
}
