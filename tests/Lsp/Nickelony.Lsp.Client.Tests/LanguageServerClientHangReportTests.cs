using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Runs a client against a real fake-server process that stops answering and checks the one entry it logs.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class LanguageServerClientHangReportTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task AnUnresponsiveMark_LogsTheWaitingRequestsEvenThoughTheBoundHasNotPassed()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		string logFile = NewLogFile();

		LanguageServerClient client = CreateHangingClient(logger, logFile);

		try
		{
			await StartAsync(client).ConfigureAwait(false);

			Task hung = client.SendRequestAsync<object?>("example/echo", new { value = "ping" }, CancellationToken.None);
			await WaitForServerToReadAsync(logFile, "example/echo").ConfigureAwait(false);

			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));

			string report = Assert.ContainsSingle(ReportsOf(logger));

			Assert.Contains("the request 'example/echo'", report);
			Assert.Contains("marked unresponsive", report);

			await EndSessionAsync(client).ConfigureAwait(false);
			_ = await Assert.ThrowsAsync<Exception>(() => hung).ConfigureAwait(false);
		}
		finally
		{
			await EndSessionAsync(client).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ATeardownWithARequestStillWaiting_LogsItBeforeTheSessionEnds()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		string logFile = NewLogFile();

		LanguageServerClient client = CreateHangingClient(logger, logFile);

		await StartAsync(client).ConfigureAwait(false);

		Task hung = client.SendRequestAsync<object?>("example/echo", new { value = "ping" }, CancellationToken.None);
		await WaitForServerToReadAsync(logFile, "example/echo").ConfigureAwait(false);

		await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45), TestContext.CancellationToken).ConfigureAwait(false);

		string report = Assert.ContainsSingle(ReportsOf(logger));

		Assert.Contains("the request 'example/echo'", report);
		Assert.Contains("torn down", report);

		_ = await Assert.ThrowsAsync<Exception>(() => hung).ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task AServerThatStopsAnswering_ProducesOneBoundedLogEntryWithItsLastMessages()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				"dotnet",

				new LanguageServerLaunchOptions
				{
					ServerArguments =
					[
						LanguageServerClientRealProcessTests.GetFakeServerAssemblyPath(),
						"--capabilities",
						"""{"textDocumentSync":2}""",
						"--hang-after-initialize",
					],
				}
			),

			options: LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.FromSeconds(30),
				ShutdownRequestTimeout = TimeSpan.FromSeconds(60),
				HangReport = HangReportOptions.Default with { RequestWaitBound = TimeSpan.FromMilliseconds(300) },
			},

			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			LanguageServerStartupResult started = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(90), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(started.Succeeded);

			using var requestCancellation = new CancellationTokenSource();

			Task hung = client.SendRequestAsync<object?>("example/echo", new { value = "ping" }, requestCancellation.Token);

			// The wait bound applies to every request, so a server process that starts slowly makes the client report the initialize request as well.
			// The stall under test is the echo request, so the test waits for and counts the reports that name it.
			await TestPolling
				.UntilAsync(
					() => EchoReportsOf(logger).Count > 0,
					TimeSpan.FromSeconds(30),
					"The client should log the hang report of the echo request."
				)
				.ConfigureAwait(false);

			// A second request behind the first does not repeat the report.
			Task secondHung = client.SendRequestAsync<object?>("example/echo", new { value = "pong" }, requestCancellation.Token);
			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.CancellationToken).ConfigureAwait(false);

			List<string> reports = EchoReportsOf(logger);

			Assert.HasCount(1, reports);
			Assert.Contains("the request 'example/echo'", reports[0]);
			Assert.Contains("initialize", reports[0]);
			Assert.Contains("workspace/didChangeConfiguration", reports[0]);
			Assert.IsLessThan(8192, reports[0].Length);

			await requestCancellation.CancelAsync().ConfigureAwait(false);

			await Assert.ThrowsAsync<OperationCanceledException>(() => hung).ConfigureAwait(false);
			await Assert.ThrowsAsync<OperationCanceledException>(() => secondHung).ConfigureAwait(false);
		}
		finally
		{
			_ = client.TryMarkConnectionUnresponsive(client.ConnectionGeneration);
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	private static string NewLogFile() => Path.Combine(Path.GetTempPath(), $"fake-server-log-{Guid.NewGuid():N}.txt");

	private static List<string> ReportsOf(RecordingLogger logger) =>
		[.. logger.Logs.Where(static log => log.Contains("has waited", StringComparison.Ordinal))];

	private static List<string> EchoReportsOf(RecordingLogger logger) =>
		[.. ReportsOf(logger).Where(static report => report.Contains("the request 'example/echo'", StringComparison.Ordinal))];

	// The report bound stays at its default, so a report in these tests comes from the mark or the teardown and not from the timer.
	private static LanguageServerClient CreateHangingClient(RecordingLogger logger, string logFile)
	{
		return new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				"dotnet",

				new LanguageServerLaunchOptions
				{
					ServerArguments =
					[
						LanguageServerClientRealProcessTests.GetFakeServerAssemblyPath(),
						"--capabilities",
						"""{"textDocumentSync":2}""",
						"--hang-after-initialize",
						"--log-file",
						logFile,
					],
				}
			),

			options: LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.FromSeconds(30),
				ShutdownRequestTimeout = TimeSpan.FromMilliseconds(500),
			},

			logger: logger.CreateLogger<LanguageServerClient>()
		);
	}

	private async Task StartAsync(LanguageServerClient client)
	{
		LanguageServerStartupResult started = await client
			.EnsureStartedAsync(CancellationToken.None)
			.WaitAsync(TimeSpan.FromSeconds(90), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(started.Succeeded);
	}

	private static Task WaitForServerToReadAsync(string logFile, string method) =>
		TestPolling.UntilAsync(() => ServerLogContains(logFile, method), TimeSpan.FromSeconds(30), $"The server should read '{method}'.");

	// The server appends to the file while it runs, so the read shares it.
	private static bool ServerLogContains(string logFile, string method)
	{
		if (!File.Exists(logFile))
			return false;

		using var stream = new FileStream(path: logFile, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite);
		using var reader = new StreamReader(stream);

		return reader.ReadToEnd().Split('\n').Contains(method);
	}

	// A hung server would spend the whole shutdown budget at disposal, so the test ends its session the way a host does.
	private async Task EndSessionAsync(LanguageServerClient client)
	{
		_ = client.TryMarkConnectionUnresponsive(client.ConnectionGeneration);
		await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45), TestContext.CancellationToken).ConfigureAwait(false);
	}
}
