using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Exercises the client over the real stdio transport against the compiled fake server.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class LanguageServerClientRealProcessTests
{
	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WithRealProcess_CompletesHandshakeCapturesStandardErrorAndShutsDown()
	{
		string fakeServerAssemblyPath = GetFakeServerAssemblyPath();

		using var logger = new RecordingLogger(LogLevel.Debug);

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			InitializeRequestTimeout = TimeSpan.FromSeconds(30),
			ShutdownRequestTimeout = TimeSpan.FromSeconds(10),
			RequireTextDocumentSynchronization = false,
		};

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				GetDotnetExecutableName(),
				new StdioLanguageServerTransportOptions { ServerArguments = [fakeServerAssemblyPath] }
			),

			hooks: null,
			options,
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			// The dotnet host runs the compiled fake server, so process spawning, stream wiring, framing, and
			// standard-error reader all run on real pipes in this test.
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(result.Succeeded, $"The real process handshake should complete. Logs: {string.Join("; ", logger.Logs)}");
			Assert.IsTrue(client.IsReady);
			Assert.AreEqual(1L, client.ConnectionGeneration);
			Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);
			Assert.IsNull(result.Exception);

			await WaitForLogAsync(logger, "fake-server stderr marker", TimeSpan.FromSeconds(10)).ConfigureAwait(false);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}

		Assert.IsFalse(client.IsReady);
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => client.EnsureStartedAsync(CancellationToken.None)).ConfigureAwait(false);
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WithServerAdvertisedCapabilities_CompletesTheDefaultOptionsHandshake()
	{
		string fakeServerAssemblyPath = GetFakeServerAssemblyPath();

		using var logger = new RecordingLogger(LogLevel.Debug);

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			InitializeRequestTimeout = TimeSpan.FromSeconds(30),
			ShutdownRequestTimeout = TimeSpan.FromSeconds(10),
		};

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				GetDotnetExecutableName(),
				new StdioLanguageServerTransportOptions { ServerArguments = [fakeServerAssemblyPath, "--capabilities", """{"textDocumentSync":2}"""] }
			),

			hooks: null,
			options,
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			// The default options require text-document synchronization, so the server-advertised capability payload
			// is what lets a default-options handshake succeed against the compiled fake server.
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(result.Succeeded, $"The scripted-capability handshake should complete. Logs: {string.Join("; ", logger.Logs)}");
			Assert.IsTrue(client.IsReady);
			Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
			Assert.IsNull(result.Exception);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task SendRequestAsync_BeyondTheInitializeHandshake_RoundTripsThroughTheStdioTransport()
	{
		string fakeServerAssemblyPath = GetFakeServerAssemblyPath();

		using var logger = new RecordingLogger(LogLevel.Debug);

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			InitializeRequestTimeout = TimeSpan.FromSeconds(30),
			ShutdownRequestTimeout = TimeSpan.FromSeconds(10),
		};

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				GetDotnetExecutableName(),
				new StdioLanguageServerTransportOptions { ServerArguments = [fakeServerAssemblyPath, "--capabilities", """{"textDocumentSync":2}"""] }
			),

			hooks: null,
			options,
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			LanguageServerStartupResult startResult = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(startResult.Succeeded, $"The handshake should complete before the round trip. Logs: {string.Join("; ", logger.Logs)}");

			// The fake server answers this request over the real stdio pipes, so this proves a request/response round
			// trip beyond the initialize handshake on the actual transport rather than a scripted one.
			JsonElement result = await client
				.SendRequestAsync<JsonElement>("example/echo", new { value = "ping" }, CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.AreEqual("ping", result.GetProperty("echoed").GetProperty("value").GetString());
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task SendRequestAsync_ForARequestTheServerDoesNotKnow_ThrowsARejectionThatCarriesMethodNotFound()
	{
		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				GetDotnetExecutableName(),
				new StdioLanguageServerTransportOptions { ServerArguments = [GetFakeServerAssemblyPath(), "--capabilities", """{"textDocumentSync":2}"""] }
			),

			options: LanguageServerClientOptions.Default with { InitializeRequestTimeout = TimeSpan.FromSeconds(30), ShutdownRequestTimeout = TimeSpan.FromSeconds(10) }
		);

		try
		{
			LanguageServerStartupResult startResult = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(startResult.Succeeded);

			LanguageServerRequestRejectedException rejection = await Assert
				.ThrowsExactlyAsync<LanguageServerRequestRejectedException>(() =>
					client.SendRequestAsync<JsonElement>("example/unknown", new { }, CancellationToken.None)
				)
				.ConfigureAwait(false);

			Assert.AreEqual(-32601, rejection.ErrorCode);
			Assert.IsTrue(client.IsReady);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WhenTheServerExitsBeforeTheHandshake_ReturnsAFailedResultThatNamesTheExitCodeAndKeepsTheStandardErrorContext()
	{
		string fakeServerAssemblyPath = GetFakeServerAssemblyPath();

		using var logger = new RecordingLogger(LogLevel.Debug);

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			InitializeRequestTimeout = TimeSpan.FromSeconds(30),
			RequireTextDocumentSynchronization = false,
		};

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: new StdioLanguageServerTransport(
				GetDotnetExecutableName(),
				new StdioLanguageServerTransportOptions { ServerArguments = [fakeServerAssemblyPath, "--exit-immediately"] }
			),

			hooks: null,
			options,
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsFalse(result.Succeeded);
			Assert.IsFalse(client.IsReady);

			// The result does not depend on whether the exit came before or after the initialize request.
			LanguageServerConnectionUnavailableException failure = Assert.IsExactInstanceOfType<LanguageServerConnectionUnavailableException>(
				result.Exception,
				$"The failure was: {result.Exception}"
			);

			Assert.Contains("exited with code 3", failure.Message);

			// The crash output written before the exit must still be captured for diagnostics.
			await WaitForLogAsync(logger, "fake-server exiting immediately by request", TimeSpan.FromSeconds(10)).ConfigureAwait(false);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithMissingExecutable_ReturnsANotReadyResultWithTheFailure()
	{
		string missingExecutablePath = Path.Combine(Path.GetTempPath(), $"missing-language-server-{Guid.NewGuid():N}.exe");
		using var logger = new RecordingLogger(LogLevel.Debug);

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: new StdioLanguageServerTransport(missingExecutablePath),
			options: LanguageServerClientOptions.Default,
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsFalse(result.Succeeded);
			Assert.IsFalse(client.IsReady);
			Assert.IsNotNull(result.Exception);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	private static Task WaitForLogAsync(RecordingLogger logger, string expectedText, TimeSpan timeout)
	{
		return TestPolling.UntilAsync(
			() => logger.Logs.Any(log => log.Contains(expectedText, StringComparison.Ordinal)),
			timeout,
			$"Expected a log entry containing '{expectedText}'."
		);
	}

	/// <summary>The path of the compiled fake server assembly, injected at build time.</summary>
	/// <returns>The fake server assembly path.</returns>
	/// <exception cref="AssertFailedException">The build output was not found, which means the test project build is broken.</exception>
	internal static string GetFakeServerAssemblyPath()
	{
		string? assemblyPath = typeof(LanguageServerClientRealProcessTests)
			.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(attribute => attribute.Key == "FakeServerAssemblyPath")
			?.Value;

		if (assemblyPath is { Length: > 0 } && File.Exists(assemblyPath))
			return assemblyPath;

		throw new AssertFailedException(
			$"The fake server assembly was not found at '{assemblyPath}'; the test-project build must produce Nickelony.Lsp.Client.Tests.FakeServer.dll."
		);
	}

	/// <summary>Returns the dotnet host command that runs the fake server assembly.</summary>
	/// <returns>The dotnet host command name.</returns>
	private static string GetDotnetExecutableName() => "dotnet";

	public required TestContext TestContext { get; set; }
}
