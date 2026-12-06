using System.IO.Pipes;
using ModelContextProtocol.Client;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Pins the events with which a host learns that an agent attached, left, or cannot attach.</summary>
[TestClass]
public sealed class CommandMcpServerEventTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private static CommandDescriptor Command() => CommandDescriptor.Create<int>("rooms.count", CommandKind.Query, (_, _) => Task.FromResult(1));

	[TestMethod]
	public async Task AgentConnectedAndDisconnected_AnAgentThatAttachesAndLeaves_RaiseOneEventEach()
	{
		await using var host = McpTestHost.Start([Command()]);

		var connected = new List<long>();
		var disconnected = new List<long>();

		host.Server.AgentConnected += (_, e) =>
		{
			lock (connected)
				connected.Add(e.SessionId);
		};

		host.Server.AgentDisconnected += (_, e) =>
		{
			lock (disconnected)
				disconnected.Add(e.SessionId);
		};

		McpClient client = await host.ConnectAsync();

		await TestPolling.UntilAsync(() => Snapshot(connected).Length == 1, s_timeout, "The server raised no AgentConnected event.");
		Assert.IsEmpty(Snapshot(disconnected));

		await host.DisconnectAsync(client);

		await TestPolling.UntilAsync(() => Snapshot(disconnected).Length == 1, s_timeout, "The server raised no AgentDisconnected event.");
		Assert.AreSequenceEqual(Snapshot(connected), Snapshot(disconnected));
	}

	[TestMethod]
	public async Task AgentConnected_TwoAgents_CarryDifferentSessionNumbers()
	{
		await using var host = McpTestHost.Start([Command()]);

		var connected = new List<long>();

		host.Server.AgentConnected += (_, e) =>
		{
			lock (connected)
				connected.Add(e.SessionId);
		};

		await host.ConnectAsync();
		await host.ConnectAsync();

		await TestPolling.UntilAsync(() => Snapshot(connected).Length == 2, s_timeout, "The server raised no second AgentConnected event.");
		Assert.AreEqual(2, Snapshot(connected).Distinct().Count());
	}

	[TestMethod]
	public async Task AgentConnected_AHandlerThatThrows_LeavesTheSessionWorking()
	{
		await using var host = McpTestHost.Start([Command()]);

		host.Server.AgentConnected += (_, _) => throw new InvalidOperationException("handler");

		McpClient client = await host.ConnectAsync();

		Assert.AreNotEqual(true, (await client.CallAsync("list_commands")).IsError);
	}

	[TestMethod]
	public async Task AcceptLoopStopped_TheLoopFailsAfterAnAgentConnected_RaisesTheEventOnceWithTheFailure()
	{
		string name = McpTestHost.UniqueName();
		var runner = new CommandRunner(new CommandCatalog([Command()]));
		int created = 0;

		await using var server = CommandMcpServer.StartCore(
			name,
			runner,
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ApproveEveryRun = true },
			logger: null,

			createPipe: (pipeName, isFirstInstance) =>
			{
				if (Interlocked.Increment(ref created) > 1)
					throw new IOException("injected");

				return UserPipeOperations.CreateServer(pipeName, isFirstInstance);
			}
		);

		var stopped = new List<AcceptLoopStoppedEventArgs>();

		server.AcceptLoopStopped += (_, e) =>
		{
			lock (stopped)
				stopped.Add(e);
		};

		// The first agent takes the listening instance, and the loop then fails to create the next one.
		await using NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);

		await TestPolling.UntilAsync(() => Snapshot(stopped).Length == 1, s_timeout, "The server raised no AcceptLoopStopped event.");

		Assert.AreEqual("injected", Snapshot(stopped)[0].Exception.Message);
	}

	[TestMethod]
	public async Task AcceptLoopStopped_ADisposedServer_RaisesNothing()
	{
		var host = McpTestHost.Start([Command()]);
		int raised = 0;

		host.Server.AcceptLoopStopped += (_, _) => Interlocked.Increment(ref raised);

		await host.DisposeAsync();
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(0, Volatile.Read(ref raised));
	}

	[TestMethod]
	public void EventArgs_ANullException_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new AcceptLoopStoppedEventArgs(null!));
		Assert.AreEqual(3, new AgentConnectedEventArgs(3).SessionId);
		Assert.AreEqual(4, new AgentDisconnectedEventArgs(4).SessionId);
	}

	private static T[] Snapshot<T>(List<T> list)
	{
		lock (list)
			return [.. list];
	}
}
