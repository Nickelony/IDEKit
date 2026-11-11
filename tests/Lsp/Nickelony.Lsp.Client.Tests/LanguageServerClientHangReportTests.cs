using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Runs a client against a real fake-server process that stops answering and checks the one entry it logs.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class LanguageServerClientHangReportTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task AServerThatStopsAnswering_ProducesOneBoundedLogEntryWithItsLastMessages()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				"dotnet",

				new StdioLanguageServerTransportOptions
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

			await TestPolling
				.UntilAsync(
					() => logger.Logs.Any(static log => log.Contains("has waited", StringComparison.Ordinal)),
					TimeSpan.FromSeconds(30),
					"The client should log the hang report."
				)
				.ConfigureAwait(false);

			// A second request behind the first does not repeat the report.
			Task secondHung = client.SendRequestAsync<object?>("example/echo", new { value = "pong" }, requestCancellation.Token);
			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.CancellationToken).ConfigureAwait(false);

			string[] reports = [.. logger.Logs.Where(static log => log.Contains("has waited", StringComparison.Ordinal))];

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
}
