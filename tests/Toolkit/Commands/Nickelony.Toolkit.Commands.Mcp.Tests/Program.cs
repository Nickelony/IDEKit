using System.Globalization;

using Nickelony.Toolkit.Commands.Mcp;

// The relay tests start this assembly as a process, the way an agent's configuration starts the executable of a host with a flag.
if (args is ["--mcp-relay", var name])
	return await CommandMcpRelay.RunAsync(name);

// A relay with a short wait, so the test of an application that is not running does not wait for the default.
if (args is ["--mcp-relay-wait", var shortName, var milliseconds])
{
	using Stream input = Console.OpenStandardInput();
	using Stream output = Console.OpenStandardOutput();

	return await CommandMcpRelay.RunAsync(
		name: shortName,
		input,
		output,
		error: Console.Error,
		connectTimeout: TimeSpan.FromMilliseconds(int.Parse(milliseconds, CultureInfo.InvariantCulture)),
		cancellationToken: CancellationToken.None
	);
}

return 2;
