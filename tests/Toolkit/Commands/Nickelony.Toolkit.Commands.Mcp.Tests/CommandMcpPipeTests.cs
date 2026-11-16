namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Covers the pipe name of the agent bridge; the pipe itself is covered with the per-user pipes
/// of <c>Nickelony.Toolkit.UserPipes</c>.
/// </summary>
[TestClass]
public sealed class CommandMcpPipeTests
{
	[TestMethod]
	public void PipeName_HoldsTheBridgePrefixAndTheName()
	{
		string pipeName = CommandMcpPipe.PipeName("tomb-editor");

		Assert.StartsWith("nmcp.tomb-editor.", pipeName);
		Assert.AreNotEqual(pipeName, CommandMcpPipe.PipeName("tomb-viewer"));
	}
}
