using System.Text.Json;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// The allowances of allow-once that one tool request holds between its question and its run, so a tool that asks
/// before it runs is not asked a second time for the same call.
/// </summary>
/// <remarks>
/// A grant covers one run of one command with the arguments the person saw, and the call
/// of the run consumes it, whether or not the command runs. The grants die with the request, so the next request
/// asks again.
/// </remarks>
internal sealed class CommandMcpGrantTracker
{
	private readonly object _sync = new();
	private readonly Dictionary<(string CommandId, string Arguments), int> _grants = [];

	/// <summary>Records that the person allowed one run of the command with these arguments.</summary>
	/// <param name="commandId">The id of the command.</param>
	/// <param name="arguments">The arguments of the call the person saw, or <see langword="null"/> for none.</param>
	internal void Add(string commandId, JsonElement? arguments)
	{
		(string, string) key = (commandId, CommandMcpApprovalGate.GetArgumentsKey(arguments));

		lock (_sync)
			_grants[key] = _grants.GetValueOrDefault(key) + 1;
	}

	/// <summary>Uses up a grant for one run of the command with these arguments.</summary>
	/// <param name="commandId">The id of the command.</param>
	/// <param name="arguments">The arguments of the run, or <see langword="null"/> for none.</param>
	/// <returns>Whether a grant covered the run, in which case the run needs no question.</returns>
	internal bool TryConsume(string commandId, JsonElement? arguments)
	{
		(string, string) key = (commandId, CommandMcpApprovalGate.GetArgumentsKey(arguments));

		lock (_sync)
		{
			if (!_grants.TryGetValue(key, out int count))
				return false;

			if (count == 1)
				_grants.Remove(key);
			else
				_grants[key] = count - 1;

			return true;
		}
	}
}
