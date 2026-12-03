using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Names the per-user pipe of the agent bridge of an application, which no other feature of that application shares.
/// </summary>
internal static class CommandMcpPipe
{
	private const string PipePrefix = "nmcp";

	/// <summary>
	/// The pipe name of an application name, which holds a tag of the current user so users of one machine never share
	/// a pipe.
	/// </summary>
	internal static string PipeName(string name) => UserPipeOperations.PipeName(PipePrefix, name);
}
