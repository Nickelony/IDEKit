using System.Diagnostics;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Restarts real fake-server processes that answer, or do not answer, the shutdown sequence.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class LanguageServerClientUnresponsiveRestartTests
{
	// Far above what a restart that skips the shutdown wait takes, and far below the budget it would otherwise spend.
	private static readonly TimeSpan s_shutdownBudget = TimeSpan.FromSeconds(60);
	private static readonly TimeSpan s_fastRestartLimit = TimeSpan.FromSeconds(25);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAnUnresponsiveServer_StartsTheNewSessionWithoutTheShutdownWait()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(logFile, ["--hang-after-initialize"], probe: null);

		try
		{
			await StartAsync(client);
			long hungGeneration = client.ConnectionGeneration;

			Assert.IsTrue(client.TryMarkConnectionUnresponsive(hungGeneration));

			var stopwatch = Stopwatch.StartNew();
			LanguageServerStartupResult restart = await StartAsync(client);
			stopwatch.Stop();

			Assert.IsTrue(restart.Succeeded);
			Assert.AreEqual(hungGeneration + 1, client.ConnectionGeneration);
			Assert.IsLessThan(s_fastRestartLimit, stopwatch.Elapsed);

			string[] received = ReadLog(logFile);

			Assert.DoesNotContain("shutdown", received);
			Assert.DoesNotContain("exit", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatIsNotMarkedUnresponsive_StillSendsShutdownAndExit()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(logFile, [], probe: null);

		try
		{
			await StartAsync(client);
			long firstGeneration = client.ConnectionGeneration;

			Assert.IsTrue(client.TryMarkConnectionUnhealthy(firstGeneration));
			await StartAsync(client);

			Assert.AreEqual(firstGeneration + 1, client.ConnectionGeneration);

			string[] received = ReadLog(logFile);

			Assert.Contains("shutdown", received);
			Assert.Contains("exit", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatAnswersTheProbe_StillAttemptsTheShutdown()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(
			logFile,
			serverFlags: ["--hang-after-initialize", "--answer-ping"],
			probe: new ResponsivenessProbe { Method = "example/ping", Timeout = TimeSpan.FromSeconds(10) },
			shutdownRequestTimeout: TimeSpan.FromMilliseconds(500)
		);

		try
		{
			await StartAsync(client);
			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));
			await StartAsync(client);

			string[] received = ReadLog(logFile);

			Assert.Contains("example/ping", received);
			Assert.Contains("shutdown", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatAnswersTheProbeWithAnError_StillAttemptsTheShutdown()
	{
		string logFile = NewLogFile();

		// The fake server answers a request it does not know with the MethodNotFound error.
		LanguageServerClient client = CreateClient(logFile, serverFlags: [], probe: new ResponsivenessProbe { Method = "example/unknown" });

		try
		{
			await StartAsync(client);
			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));
			await StartAsync(client);

			string[] received = ReadLog(logFile);

			Assert.Contains("example/unknown", received);
			Assert.Contains("shutdown", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatAnswersTheProbeWithRequestCancelled_StillAttemptsTheShutdown()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(
			logFile,
			serverFlags: ["--hang-after-initialize", "--cancel-ping"],
			probe: new ResponsivenessProbe { Method = "example/ping", Timeout = TimeSpan.FromSeconds(10) },
			shutdownRequestTimeout: TimeSpan.FromMilliseconds(500)
		);

		try
		{
			await StartAsync(client);
			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));
			await StartAsync(client);

			string[] received = ReadLog(logFile);

			Assert.Contains("example/ping", received);
			Assert.Contains("shutdown", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatIgnoresTheProbe_TerminatesItWithoutTheShutdown()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(
			logFile,
			["--hang-after-initialize"],
			new ResponsivenessProbe { Method = "example/ping", Timeout = TimeSpan.FromMilliseconds(500) }
		);

		try
		{
			await StartAsync(client);
			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));

			var stopwatch = Stopwatch.StartNew();
			await StartAsync(client);
			stopwatch.Stop();

			Assert.IsLessThan(s_fastRestartLimit, stopwatch.Elapsed);

			string[] received = ReadLog(logFile);

			Assert.Contains("example/ping", received);
			Assert.DoesNotContain("shutdown", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task ARestartOfAServerThatRejectsTheUnknownRequestProbe_StillAttemptsTheShutdown()
	{
		string logFile = NewLogFile();

		LanguageServerClient client = CreateClient(logFile, serverFlags: [], probe: ResponsivenessProbe.UnknownRequest);

		try
		{
			await StartAsync(client);
			Assert.IsTrue(client.TryMarkConnectionUnresponsive(client.ConnectionGeneration));
			await StartAsync(client);

			string[] received = ReadLog(logFile);

			Assert.Contains(ResponsivenessProbe.UnknownRequest.Method, received);
			Assert.Contains("shutdown", received);
		}
		finally
		{
			await DisposeAsync(client);
		}
	}

	[TestMethod]
	public void TheUnknownRequestProbe_NamesAMethodOfTheReservedNamespace() =>
		Assert.StartsWith("$/", ResponsivenessProbe.UnknownRequest.Method);

	[TestMethod]
	public void TheProbe_RejectsAMethodThatIsBlankAndATimeoutThatIsNotPositive()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ResponsivenessProbe { Method = " " });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ResponsivenessProbe { Method = "example/ping", Timeout = TimeSpan.Zero });
		Assert.AreEqual(TimeSpan.FromSeconds(2), new ResponsivenessProbe { Method = "example/ping" }.Timeout);
	}

	private static string NewLogFile() => Path.Combine(Path.GetTempPath(), $"fake-server-log-{Guid.NewGuid():N}.txt");

	// A server that is still ending appends to the file, so the read shares it.
	private static string[] ReadLog(string logFile)
	{
		if (!File.Exists(logFile))
			return [];

		using var stream = new FileStream(path: logFile, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite);
		using var reader = new StreamReader(stream);

		return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
	}

	private static LanguageServerClient CreateClient(
		string logFile,
		string[] serverFlags,
		ResponsivenessProbe? probe,
		TimeSpan? shutdownRequestTimeout = null
	)
	{
		string[] arguments =
		[
			LanguageServerClientRealProcessTests.GetFakeServerAssemblyPath(),
			"--capabilities",
			"""{"textDocumentSync":2}""",
			"--log-file",
			logFile,
			.. serverFlags,
		];

		return new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: new StdioLanguageServerTransport("dotnet", new StdioLanguageServerTransportOptions { ServerArguments = arguments }),

			options: LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.FromSeconds(30),
				ShutdownRequestTimeout = shutdownRequestTimeout ?? s_shutdownBudget,
				ResponsivenessProbe = probe,
			}
		);
	}

	private async Task<LanguageServerStartupResult> StartAsync(LanguageServerClient client)
	{
		LanguageServerStartupResult result = await client
			.EnsureStartedAsync(CancellationToken.None)
			.WaitAsync(TimeSpan.FromSeconds(90), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(result.Succeeded, $"The start failed: {result.Exception}");

		return result;
	}

	// A hung server would spend the whole shutdown budget at disposal, so the test ends its session the way a host does.
	private async Task DisposeAsync(LanguageServerClient client)
	{
		_ = client.TryMarkConnectionUnresponsive(client.ConnectionGeneration);
		await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(45), TestContext.CancellationToken).ConfigureAwait(false);
	}
}
