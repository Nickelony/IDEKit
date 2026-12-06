using System.Diagnostics;
using System.IO.Pipes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpServerLifetimeTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private static readonly CommandMcpServerOptions s_approvingOptions = new() { ApproveEveryRun = true };

	[TestMethod]
	public async Task Start_IsTheOnlyThingThatOpensThePipe()
	{
		string name = McpTestHost.UniqueName();
		string pipeName = CommandMcpPipe.PipeName(name);

		Assert.IsFalse(UserPipeOperations.IsServed(pipeName), "Nothing listens until a host starts the server.");

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), name: name);

		Assert.IsTrue(UserPipeOperations.IsServed(pipeName));
	}

	[TestMethod]
	public async Task Start_ANameThatIsAlreadyServed_ThrowsAndLeavesTheFirstServerWorking()
	{
		await using var first = McpTestHost.Start(new RecordingMcpCommands().All());

		IOException exception = Assert.ThrowsExactly<IOException>(() => McpTestHost.Start(new RecordingMcpCommands().All(), name: first.Name));

		Assert.Contains($"'{first.Name}'", exception.Message);
		Assert.Contains("Give each running instance of the application its own name.", exception.Message);

		McpClient client = await first.ConnectAsync();
		Assert.AreNotEqual(true, (await client.CallAsync("list_commands")).IsError);
	}

	[TestMethod]
	public async Task Start_ADifferentName_RunsBesideTheFirst()
	{
		await using var first = McpTestHost.Start(new RecordingMcpCommands().All());
		await using var second = McpTestHost.Start(new RecordingMcpCommands().All());

		McpClient firstClient = await first.ConnectAsync();
		McpClient secondClient = await second.ConnectAsync();

		Assert.AreEqual(first.Name, firstClient.ServerInfo?.Name);
		Assert.AreEqual(second.Name, secondClient.ServerInfo?.Name);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("has space")]
	[DataRow("slash/name")]
	[DataRow("back\\slash")]
	[DataRow("colon:name")]
	[DataRow("123456789012345678901234x")]
	public void Start_AnInvalidName_Throws(string name)
	{
		var runner = new CommandRunner(new CommandCatalog([]));
		var options = new CommandMcpServerOptions { ApproveEveryRun = true };

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CommandMcpServer.Start(name, runner, _ => true, options));

		Assert.AreEqual("name", exception.ParamName);
	}

	[TestMethod]
	public void Start_ANullName_ThrowsArgumentNull()
	{
		var runner = new CommandRunner(new CommandCatalog([]));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandMcpServer.Start(null!, runner, _ => true, s_approvingOptions));
	}

	[TestMethod]
	public void Start_ANullRunnerRuleOrOptions_Throws()
	{
		var catalog = new CommandCatalog([]);

		Assert.ThrowsExactly<ArgumentNullException>(() => CommandMcpServer.Start("x", null!, _ => true, s_approvingOptions));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandMcpServer.Start("x", new CommandRunner(catalog), null!, s_approvingOptions));

		ArgumentNullException withoutOptions = Assert.ThrowsExactly<ArgumentNullException>(
			() => CommandMcpServer.Start("x", new CommandRunner(catalog), _ => true, options: null!)
		);

		Assert.AreEqual("options", withoutOptions.ParamName);
	}

	[TestMethod]
	public async Task Start_OptionsThatSetNoWayToApprove_ThrowAndServeNoName()
	{
		string name = McpTestHost.UniqueName();
		var runner = new CommandRunner(new CommandCatalog([]));

		// The default options and an options value that set other members all set no way to approve a run.
		ArgumentException withDefault = Assert.ThrowsExactly<ArgumentException>(() => CommandMcpServer.Start(name, runner, _ => true, CommandMcpServerOptions.Default));
		ArgumentException withOther = Assert.ThrowsExactly<ArgumentException>(
			() => CommandMcpServer.Start(name, runner, _ => true, new CommandMcpServerOptions { Instructions = "Room ids start at 1." })
		);

		Assert.AreEqual("options", withDefault.ParamName);
		Assert.AreEqual("options", withOther.ParamName);
		Assert.Contains("ApproveEveryRun", withDefault.Message);

		// The refusal comes before the pipe is served, so the same name starts at once with a way to approve set.
		Assert.IsFalse(UserPipeOperations.IsServed(CommandMcpPipe.PipeName(name)));

		await using var host = McpTestHost.Start([], name: name);

		Assert.IsTrue(UserPipeOperations.IsServed(CommandMcpPipe.PipeName(name)));
	}

	[TestMethod]
	public async Task Start_ApproveEveryRunAlone_StartsAServerThatServesAnAgent()
	{
		await using var host = McpTestHost.Start([], serverOptions: new CommandMcpServerOptions { ApproveEveryRun = true });

		McpClient client = await host.ConnectAsync();

		Assert.IsNotNull(client.ServerInfo);
	}

	[TestMethod]
	public async Task Start_ANameOfTheLongestAllowedLength_Works()
	{
		string name = new('n', UserPipeOperations.MaxNameCharacters);

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), name: name);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual(name, client.ServerInfo?.Name);
	}

	[TestMethod]
	public async Task MoreAgentsInTurnThanThePipeHasInstances_AreEachServed()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		// The session of an agent that left frees its instance, so the pipe serves any number of agents in turn.
		for (int index = 0; index < UserPipeOperations.MaxInstances * 2; index++)
		{
			McpClient client = await host.ConnectAsync();

			Assert.AreNotEqual(true, (await client.CallAsync("run_command", """{"id":"rooms.list"}""")).IsError);

			await host.DisconnectAsync(client);
		}
	}

	[TestMethod]
	public async Task TwoAgentsAtOnce_AreBothServedIndependently()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());

		McpClient first = await host.ConnectAsync();
		McpClient second = await host.ConnectAsync();

		Task<CallToolResult> waiting = first.CallAsync("run_command", """{"id":"test.wait"}""");
		await commands.WaitStarted.Task.WaitAsync(s_timeout);

		CallToolResult answer = await second.CallAsync("run_command", """{"id":"rooms.list"}""").WaitAsync(s_timeout);

		Assert.AreNotEqual(true, answer.IsError, "The second agent is served while the first one waits for its command.");
		Assert.IsFalse(waiting.IsCompleted);
	}

	[TestMethod]
	public async Task ManyAgentsAtOnce_AreAllServed()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		McpClient[] clients = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => host.ConnectAsync()));
		CallToolResult[] answers = await Task.WhenAll(clients.Select(client => client.CallAsync("run_command", """{"id":"rooms.list"}""")));

		Assert.IsTrue(answers.All(answer => answer.IsError != true));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task AnAgentBeyondTheLimit_WaitsUntilASessionEnds()
	{
		// A Windows client cannot connect while every instance is busy. A Unix domain socket accepts the connection into the kernel backlog first,
		// so the client end connects at once and only the session waits.
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		List<NamedPipeClientStream> pipes = [];

		try
		{
			for (int index = 0; index < UserPipeOperations.MaxInstances; index++)
			{
				NamedPipeClientStream pipe = McpTestHost.ConnectPipe(host.Name);
				pipes.Add(pipe);
				await pipe.ConnectAsync(5000);
			}

			await using NamedPipeClientStream waiting = McpTestHost.ConnectPipe(host.Name);

			await Assert.ThrowsAsync<TimeoutException>(() => waiting.ConnectAsync(500));

			await pipes[0].DisposeAsync();

			await waiting.ConnectAsync(5000);
		}
		finally
		{
			foreach (NamedPipeClientStream pipe in pipes)
				await pipe.DisposeAsync();
		}
	}

	[TestMethod]
	public async Task AnAgentThatDisconnects_EndsItsOwnSessionAndNoOtherOne()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		McpClient staying = await host.ConnectAsync();
		McpClient leaving = await host.ConnectAsync();

		await host.DisconnectAsync(leaving);

		Assert.AreNotEqual(true, (await staying.CallAsync("list_commands")).IsError);
		McpClient later = await host.ConnectAsync();
		Assert.AreNotEqual(true, (await later.CallAsync("list_commands")).IsError);
	}

	[TestMethod]
	public async Task AnAgentThatDisconnectsInTheMiddleOfARun_LeavesTheServerAnsweringTheNextAgent()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient leaving = await host.ConnectAsync();

		_ = leaving.CallAsync("run_command", """{"id":"test.wait"}""");
		await commands.WaitStarted.Task.WaitAsync(s_timeout);

		await host.DisconnectAsync(leaving);

		await commands.WaitCanceled.Task.WaitAsync(s_timeout);

		McpClient next = await host.ConnectAsync();
		Assert.AreNotEqual(true, (await next.CallAsync("run_command", """{"id":"rooms.list"}""")).IsError);
	}

	[TestMethod]
	public async Task AClientThatConnectsAndSaysNothing_DoesNotStopTheServerFromServingOthers()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		await using NamedPipeClientStream silent = McpTestHost.ConnectPipe(host.Name);
		await silent.ConnectAsync(5000);

		McpClient client = await host.ConnectAsync();

		Assert.AreNotEqual(true, (await client.CallAsync("list_commands")).IsError);
	}

	[TestMethod]
	public async Task AClientThatSendsGarbage_IsDroppedAndTheServerKeepsServing()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());

		await using (NamedPipeClientStream garbage = McpTestHost.ConnectPipe(host.Name))
		{
			await garbage.ConnectAsync(5000);
			await garbage.WriteAsync("this is not json\n\u0000\u0001{{{\n"u8.ToArray());
			await garbage.FlushAsync();
		}

		McpClient client = await host.ConnectAsync();

		Assert.AreNotEqual(true, (await client.CallAsync("list_commands")).IsError);
	}

	[TestMethod]
	public async Task DisposeAsync_EndsEveryConnectionAndFreesTheName()
	{
		string name = McpTestHost.UniqueName();
		CommandMcpServer server = StartServer(name, new RecordingMcpCommands());

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		await server.DisposeAsync();

		await client.Completion.WaitAsync(s_timeout);
		Assert.IsFalse(UserPipeOperations.IsServed(CommandMcpPipe.PipeName(name)));

		await using CommandMcpServer again = StartServer(name, new RecordingMcpCommands());
		Assert.IsTrue(UserPipeOperations.IsServed(CommandMcpPipe.PipeName(name)));

		await client.DisposeAsync();
		await pipe.DisposeAsync();
	}

	[TestMethod]
	public async Task DisposeAsync_RightAfterAnAgentConnected_LeavesNoSessionRunningOrLoggingAfterItReturns()
	{
		for (int attempt = 0; attempt < 40; attempt++)
		{
			string name = McpTestHost.UniqueName();
			using var logger = new RecordingLogger();
			CommandMcpServer server = StartServer(name, new RecordingMcpCommands(), logger);

			await using NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
			await pipe.ConnectAsync(5000);

			await server.DisposeAsync();

			int entriesAtReturn = logger.Entries.Count;
			await Task.Delay(25);

			Assert.HasCount(
				entriesAtReturn,
				logger.Entries,
				$"Attempt {attempt}: a session that started during the disposal logged after DisposeAsync returned."
			);
		}
	}

	[TestMethod]
	public async Task DisposeAsync_WhileASessionStillLogsItsDisconnect_WaitsForTheLogBeforeItReturns()
	{
		var logger = new GatedDisconnectLogger();

		string name = McpTestHost.UniqueName();
		CommandMcpServer server = StartServer(name, new RecordingMcpCommands(), logger);

		var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		server.AgentConnected += (_, _) => connected.TrySetResult();

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);

		await connected.Task.WaitAsync(s_timeout);

		// The agent leaves, so the session ends by itself and stops inside the log call of its disconnect.
		await pipe.DisposeAsync();
		await logger.Reached.Task.WaitAsync(s_timeout);

		try
		{
			Task disposing = server.DisposeAsync().AsTask();

			Assert.AreNotSame(
				disposing,
				await Task.WhenAny(disposing, Task.Delay(TestPolling.AbsenceWindow)),
				"DisposeAsync returned while a session was still logging."
			);

			logger.Release();
			await disposing.WaitAsync(s_timeout);

			Assert.IsTrue(logger.Disconnects.Any(), "The session logged its disconnect before DisposeAsync returned.");
		}
		finally
		{
			logger.Release();
		}
	}

	[TestMethod]
	public async Task DisposeAsync_WhileAHandlerOfAgentDisconnectedRuns_WaitsForTheHandlerBeforeItReturns()
	{
		string name = McpTestHost.UniqueName();
		CommandMcpServer server = StartServer(name, new RecordingMcpCommands());

		var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var inHandler = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int handlerReturned = 0;

		server.AgentConnected += (_, _) => connected.TrySetResult();

		server.AgentDisconnected += (_, _) =>
		{
			inHandler.TrySetResult();
			release.Task.Wait();
			Volatile.Write(ref handlerReturned, 1);
		};

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);

		await connected.Task.WaitAsync(s_timeout);

		await pipe.DisposeAsync();
		await inHandler.Task.WaitAsync(s_timeout);

		try
		{
			Task disposing = server.DisposeAsync().AsTask();

			Assert.AreNotSame(
				disposing,
				await Task.WhenAny(disposing, Task.Delay(TestPolling.AbsenceWindow)),
				"DisposeAsync returned while a handler of AgentDisconnected was still running."
			);

			release.TrySetResult();
			await disposing.WaitAsync(s_timeout);

			Assert.AreEqual(1, Volatile.Read(ref handlerReturned), "The handler returned before DisposeAsync did.");
		}
		finally
		{
			release.TrySetResult();
		}
	}

	[TestMethod]
	public async Task TryStartSession_AfterTheDisposalListedTheSessions_StartsNoSession()
	{
		using var logger = new RecordingLogger();

		string name = McpTestHost.UniqueName();
		CommandMcpServer server = StartServer(name, new RecordingMcpCommands(), logger);

		int connectedEvents = 0;
		server.AgentConnected += (_, _) => Interlocked.Increment(ref connectedEvents);

		await server.DisposeAsync();

		int entriesAtReturn = logger.Entries.Count;

		// The accept loop accepted this connection before it saw the canceled token.
		await using NamedPipeServerStream late = UserPipeOperations.CreateServer(CommandMcpPipe.PipeName(McpTestHost.UniqueName()), isFirstInstance: true);

		Assert.IsFalse(server.TryStartSession(late));

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(0, Volatile.Read(ref connectedEvents));
		Assert.HasCount(entriesAtReturn, logger.Entries);
	}

	[TestMethod]
	public async Task DisposeAsync_CalledTwice_DoesNothingTheSecondTime()
	{
		CommandMcpServer server = StartServer(McpTestHost.UniqueName(), new RecordingMcpCommands());

		await server.DisposeAsync();
		await server.DisposeAsync();
	}

	[TestMethod]
	public async Task DisposeAsync_WhileACommandRuns_CancelsItsTokenAndReturnsPromptly()
	{
		var commands = new RecordingMcpCommands();

		string name = McpTestHost.UniqueName();
		CommandMcpServer server = StartServer(name, commands);

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		_ = client.CallAsync("run_command", """{"id":"test.wait"}""");
		await commands.WaitStarted.Task.WaitAsync(s_timeout);

		var stopwatch = Stopwatch.StartNew();
		await server.DisposeAsync();

		await commands.WaitCanceled.Task.WaitAsync(s_timeout);
		Assert.IsLessThan(TimeSpan.FromSeconds(4), stopwatch.Elapsed, "A handler that honors its token lets the server stop at once.");

		await client.DisposeAsync();
		await pipe.DisposeAsync();
	}

	[TestMethod]
	public async Task DisposeAsync_AHandlerThatIgnoresItsToken_DoesNotKeepTheHostWaitingForever()
	{
		var commands = new RecordingMcpCommands();
		string name = McpTestHost.UniqueName();
		using var logger = new RecordingLogger();
		CommandMcpServer server = StartServer(name, commands, logger);

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		_ = client.CallAsync("run_command", """{"id":"test.block"}""");
		await commands.BlockStarted.Task.WaitAsync(s_timeout);

		var stopwatch = Stopwatch.StartNew();
		await server.DisposeAsync();

		try
		{
			Assert.IsLessThan(TimeSpan.FromSeconds(20), stopwatch.Elapsed, "The wait for a stuck handler is bounded.");

			Assert.IsTrue(
				logger.Entries.Any(entry =>
					entry.Level == LogLevel.Warning && entry.Message.Contains("still running a command", StringComparison.Ordinal)
				)
			);
		}
		finally
		{
			commands.BlockRelease.Set();

			await client.DisposeAsync();
			await pipe.DisposeAsync();
		}
	}

	[TestMethod]
	public async Task DisposeAsync_WithAShortTimeout_ReturnsWhileAHandlerThatIgnoresItsTokenStillRunsAndLogsTheWarning()
	{
		var commands = new RecordingMcpCommands();
		using var logger = new RecordingLogger();

		string name = McpTestHost.UniqueName();

		var server = CommandMcpServer.Start(
			name,
			runner: new CommandRunner(new CommandCatalog(commands.All())),
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ShutdownTimeout = TimeSpan.FromMilliseconds(200), ApproveEveryRun = true },
			logger
		);

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		_ = client.CallAsync("run_command", """{"id":"test.block"}""");
		await commands.BlockStarted.Task.WaitAsync(s_timeout);

		var stopwatch = Stopwatch.StartNew();
		await server.DisposeAsync();

		try
		{
			Assert.IsLessThan(TimeSpan.FromSeconds(4), stopwatch.Elapsed, "The timeout of 200 ms, not the default of five seconds, bounds the wait.");
			Assert.IsFalse(commands.BlockRelease.IsSet, "The handler still runs.");

			Assert.IsTrue(
				logger.Entries.Any(entry =>
					entry.Level == LogLevel.Warning && entry.Message.Contains("still running a command", StringComparison.Ordinal)
				)
			);
		}
		finally
		{
			commands.BlockRelease.Set();

			await client.DisposeAsync();
			await pipe.DisposeAsync();
		}
	}

	[TestMethod]
	public void Options_ShutdownTimeout_DefaultsToFiveSeconds() =>
		Assert.AreEqual(TimeSpan.FromSeconds(5), new CommandMcpServerOptions().ShutdownTimeout);

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(100_000)]
	public void Options_ShutdownTimeoutOutsideItsRange_Throws(int seconds) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { ShutdownTimeout = TimeSpan.FromSeconds(seconds) });

	[TestMethod]
	public void Options_ShutdownTimeoutOfOneDay_IsAccepted() =>
		Assert.AreEqual(TimeSpan.FromDays(1), new CommandMcpServerOptions { ShutdownTimeout = TimeSpan.FromDays(1) }.ShutdownTimeout);

	[TestMethod]
	public async Task DisposeAsync_AHandlerThatHonorsItsToken_FinishesWithinALongTimeoutWithoutAWarning()
	{
		var commands = new RecordingMcpCommands();
		using var logger = new RecordingLogger();

		string name = McpTestHost.UniqueName();

		var server = CommandMcpServer.Start(
			name,
			runner: new CommandRunner(new CommandCatalog(commands.All())),
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ShutdownTimeout = TimeSpan.FromSeconds(30), ApproveEveryRun = true },
			logger
		);

		NamedPipeClientStream pipe = McpTestHost.ConnectPipe(name);
		await pipe.ConnectAsync(5000);
		McpClient client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe));

		_ = client.CallAsync("run_command", """{"id":"test.wait"}""");
		await commands.WaitStarted.Task.WaitAsync(s_timeout);

		await server.DisposeAsync();

		Assert.IsFalse(logger.Entries.Any(entry => entry.Level == LogLevel.Warning));

		await client.DisposeAsync();
		await pipe.DisposeAsync();
	}

	[TestMethod]
	public async Task Start_LogsEachConnectionAndDisconnection()
	{
		using var logger = new RecordingLogger();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), logger: logger);

		McpClient client = await host.ConnectAsync();

		await client.CallAsync("list_commands");
		await host.DisconnectAsync(client);

		await TestPolling.UntilAsync(() => logger.Messages.Any(message => message.Contains("disconnected", StringComparison.Ordinal)), s_timeout);

		Assert.IsTrue(logger.Messages.Any(message => message.Contains("is listening", StringComparison.Ordinal)));
		Assert.IsTrue(logger.Messages.Any(message => message.Contains("An agent connected", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Holds the log call that reports a disconnect until the test releases it, as a session thread that the scheduler
	/// pauses at that point.
	/// </summary>
	private sealed class GatedDisconnectLogger : ILogger
	{
		private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly List<string> _disconnects = [];

		public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>The disconnect messages whose log call returned.</summary>
		public IReadOnlyList<string> Disconnects
		{
			get
			{
				lock (_disconnects)
					return [.. _disconnects];
			}
		}

		public void Release() => _release.TrySetResult();

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			string message = formatter(state, exception);

			if (!message.Contains("disconnected", StringComparison.Ordinal))
				return;

			Reached.TrySetResult();
			_release.Task.Wait();

			lock (_disconnects)
				_disconnects.Add(message);
		}
	}

	private static CommandMcpServer StartServer(string name, RecordingMcpCommands commands, ILogger? logger = null)
	{
		var catalog = new CommandCatalog(commands.All());
		return CommandMcpServer.Start(
			name,
			runner: new CommandRunner(catalog),
			isExposed: _ => true,
			options: new CommandMcpServerOptions { ApproveEveryRun = true },
			logger: logger
		);
	}
}
