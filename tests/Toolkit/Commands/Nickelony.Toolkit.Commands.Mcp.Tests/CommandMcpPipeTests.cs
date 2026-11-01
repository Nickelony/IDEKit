using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpPipeTests
{
	[TestMethod]
	public void PipeName_OfTheSameNameAndUser_IsStableAcrossCalls()
	{
		Assert.AreEqual(CommandMcpPipe.PipeName("tomb-editor"), CommandMcpPipe.PipeName("tomb-editor"));
	}

	[TestMethod]
	public void PipeName_HoldsTheNameAndATagOfTheUserSoUsersNeverShareAPipe()
	{
		string pipeName = CommandMcpPipe.PipeName("tomb-editor");

		Assert.StartsWith("nmcp.tomb-editor.", pipeName);
		Assert.HasCount(8, pipeName["nmcp.tomb-editor.".Length..]);
		Assert.AreNotEqual(pipeName, CommandMcpPipe.PipeName("tomb-viewer"));
	}

	[TestMethod]
	public void PipeName_OfTheLongestName_StaysWithinTheBudgetOfAMacOsSocketPath()
	{
		string pipeName = CommandMcpPipe.PipeName(new string('n', CommandMcpPipe.MaxNameLength));

		// The socket path is the temporary folder (about 49 characters on macOS), "CoreFxPipe_" and the pipe name, and sun_path holds 103.
		Assert.IsLessThanOrEqualTo(103 - 49 - "CoreFxPipe_".Length, pipeName.Length);
	}

	[TestMethod]
	[DataRow("a")]
	[DataRow("tomb-editor")]
	[DataRow("Tomb.Editor_2")]
	public void ValidateName_AShortNameOfLettersDigitsAndSeparators_Passes(string name)
	{
		CommandMcpPipe.ValidateName(name, nameof(name));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("two words")]
	[DataRow("..\\up")]
	[DataRow("a/b")]
	[DataRow("tab\tname")]
	[DataRow("café")]
	[DataRow("1234567890123456789012345")]
	public void ValidateName_AnythingElse_Throws(string name)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CommandMcpPipe.ValidateName(name, nameof(name)));

		Assert.AreEqual("name", exception.ParamName);
	}

	[TestMethod]
	public void IsServed_APipeNobodyListensOn_IsFalse()
	{
		Assert.IsFalse(CommandMcpPipe.IsServed(CommandMcpPipe.PipeName(McpTestHost.UniqueName())));
	}

	[TestMethod]
	public async Task CreateServer_AFirstInstanceOfAPipeThatExists_IsRefusedOnWindowsAndLaterInstancesJoin()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("The first-instance flag is a Windows feature. Elsewhere the probe before the start finds a server that listens.");

			return;
		}

		string pipeName = CommandMcpPipe.PipeName(McpTestHost.UniqueName());

		await using NamedPipeServerStream first = CommandMcpPipe.CreateServer(pipeName, isFirstInstance: true);

		Assert.ThrowsExactly<UnauthorizedAccessException>(() => CommandMcpPipe.CreateServer(pipeName, isFirstInstance: true));

		await using NamedPipeServerStream later = CommandMcpPipe.CreateServer(pipeName, isFirstInstance: false);
	}

	[TestMethod]
	public async Task ThePipe_OnWindows_AllowsOnlyTheCurrentUserAndDeniesNetworkLogons()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("The security descriptor of the pipe is a Windows feature. Elsewhere the runtime checks the user of each connection.");

			return;
		}

		await using McpTestHost host = McpTestHost.Start(new RecordingMcpCommands().All());

		await using NamedPipeClientStream pipe = McpTestHost.ConnectPipe(host.Name);
		await pipe.ConnectAsync(5000);

		AssertDescriptor(pipe);
	}

	[SupportedOSPlatform("windows")]
	private static void AssertDescriptor(NamedPipeClientStream pipe)
	{
		using WindowsIdentity current = WindowsIdentity.GetCurrent();
		SecurityIdentifier user = current.Owner!;
		var network = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);

		PipeSecurity security = pipe.GetAccessControl();
		PipeAccessRule[] rules = [.. security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>()];

		Assert.AreEqual(user, security.GetOwner(typeof(SecurityIdentifier)), "The owner is the current user, which the client end checks.");
		Assert.HasCount(2, rules, "The descriptor holds a rule for the user and one that denies the network, and none for anyone else.");

		PipeAccessRule deny = rules.Single(rule => rule.AccessControlType == AccessControlType.Deny);
		Assert.AreEqual(network, deny.IdentityReference);
		Assert.AreEqual(PipeAccessRights.FullControl, deny.PipeAccessRights);

		PipeAccessRule allow = rules.Single(rule => rule.AccessControlType == AccessControlType.Allow);
		Assert.AreEqual(user, allow.IdentityReference);
	}
}
