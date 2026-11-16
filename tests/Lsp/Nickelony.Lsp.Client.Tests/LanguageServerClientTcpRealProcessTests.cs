using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Exercises the client over the real TCP transport against the compiled fake server, with the cases that the stdio
/// transport passes in <see cref="LanguageServerClientRealProcessTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class LanguageServerClientTcpRealProcessTests
{
	private const string CapabilitiesArgument = """{"textDocumentSync":2}""";

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WithAServerStartedOnAPort_CompletesHandshakeCapturesStandardErrorAndShutsDown()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		int port = TcpLanguageServerTransportTests.FindFreePort();

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: StartedOn(port, "--capabilities", CapabilitiesArgument),
			hooks: null,
			options: Options(),
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		try
		{
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(result.Succeeded, $"The handshake over TCP should complete. Logs: {string.Join("; ", logger.Logs)}");
			Assert.IsTrue(client.IsReady);
			Assert.AreEqual(1L, client.ConnectionGeneration);
			Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
			Assert.IsNull(result.Exception);

			// The standard error of a server the transport started is read as it is for a stdio server.
			await TestPolling
				.UntilAsync(
					() => logger.Logs.Any(log => log.Contains("fake-server stderr marker", StringComparison.Ordinal)),
					TimeSpan.FromSeconds(10),
					"Expected the standard error of the server in the log."
				)
				.ConfigureAwait(false);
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
	public async Task SendRequestAsync_BeyondTheInitializeHandshake_RoundTripsThroughTheTcpTransport()
	{
		int port = TcpLanguageServerTransportTests.FindFreePort();

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: StartedOn(port, "--capabilities", CapabilitiesArgument),
			options: Options()
		);

		try
		{
			Assert.IsTrue(
				(
					await client
						.EnsureStartedAsync(CancellationToken.None)
						.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
						.ConfigureAwait(false)
				).Succeeded
			);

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
	public async Task SendRequestAsync_ForARequestTheTcpServerDoesNotKnow_ThrowsARejectionThatCarriesMethodNotFound()
	{
		int port = TcpLanguageServerTransportTests.FindFreePort();

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: StartedOn(port, "--capabilities", CapabilitiesArgument),
			options: Options()
		);

		try
		{
			Assert.IsTrue(
				(
					await client
						.EnsureStartedAsync(CancellationToken.None)
						.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
						.ConfigureAwait(false)
				).Succeeded
			);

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
	public async Task EnsureStartedAsync_WhenTheTcpServerExitsBeforeItListens_ReturnsAFailedResultThatNamesTheExitCode()
	{
		int port = TcpLanguageServerTransportTests.FindFreePort();

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: StartedOn(port, "--exit-immediately"),

			options: Options() with
			{
				RequireTextDocumentSynchronization = false,
			}
		);

		try
		{
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsFalse(result.Succeeded);
			Assert.IsFalse(client.IsReady);

			Assert.IsNotNull(result.Exception);
			Assert.Contains("exited with code 3", result.Exception.Message);
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WithAMissingExecutableOverTcp_ReturnsANotReadyResultWithTheFailure()
	{
		string missingExecutablePath = Path.Combine(Path.GetTempPath(), $"missing-language-server-{Guid.NewGuid():N}.exe");

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: TcpLanguageServerTransport.Launch(missingExecutablePath, TcpLanguageServerTransportTests.FindFreePort()),
			options: LanguageServerClientOptions.Default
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

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WhenTheTcpServerListensLate_RetriesUntilItListens()
	{
		int port = TcpLanguageServerTransportTests.FindFreePort();

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],
			transport: StartedOn(port, "--capabilities", CapabilitiesArgument, "--listen-delay-ms", "1500"),
			options: Options()
		);

		try
		{
			LanguageServerStartupResult result = await client
				.EnsureStartedAsync(CancellationToken.None)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
				.ConfigureAwait(false);

			Assert.IsTrue(result.Succeeded, $"The transport should wait for the server to listen: {result.Exception}");
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_AttachedToAListeningServer_CompletesTheHandshakeAndSendsExitOnDisposal()
	{
		int port = TcpLanguageServerTransportTests.FindFreePort();

		var startInfo = new ProcessStartInfo("dotnet")
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardError = true,
		};

		foreach (string argument in TcpLanguageServerTransportTests.FakeServerArguments(port, "--capabilities", CapabilitiesArgument))
			startInfo.ArgumentList.Add(argument);

		using var server = new Process { StartInfo = startInfo };
		server.Start();

		try
		{
			// The fake server accepts one connection, so the test reads its report that it listens instead of connecting to find out.
			while (
				await server.StandardError.ReadLineAsync(TestContext.CancellationToken).ConfigureAwait(false) is { } line
				&& line != "fake-server listening"
			) { }

			var client = new LanguageServerClient(
				workspaceRootDirectoryPaths: [Path.GetTempPath()],
				transport: TcpLanguageServerTransport.Attach(port),
				options: Options()
			);

			try
			{
				LanguageServerStartupResult result = await client
					.EnsureStartedAsync(CancellationToken.None)
					.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
					.ConfigureAwait(false);

				Assert.IsTrue(result.Succeeded, $"The handshake with an attached server should complete: {result.Exception}");
				Assert.IsTrue(client.IsReady);
			}
			finally
			{
				await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
			}

			// The client's graceful sequence ends the fake server on its own `exit`, as it ends a server the client started.
			Assert.IsTrue(server.WaitForExit(TimeSpan.FromSeconds(30)), "The attached server should leave once the client sent exit.");
		}
		finally
		{
			if (!server.HasExited)
				server.Kill(entireProcessTree: true);
		}
	}

	[TestMethod]
	[Timeout(180000, CooperativeCancellation = true)]
	public async Task EnsureStartedAsync_WithAHandlerForACustomServerRequest_AnswersTheServerOverTcp()
	{
		string logFile = Path.Combine(Path.GetTempPath(), $"tcp-custom-message-{Guid.NewGuid():N}.log");
		int port = TcpLanguageServerTransportTests.FindFreePort();
		JsonElement? received = null;

		var hooks = new LanguageServerClientHooks
		{
			ServerMessages = new Dictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>
			{
				["razor/provideDynamicFileInfo"] = (parameters, _) =>
				{
					received = parameters;
					return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { text = "from-the-host" }));
				},
			},
		};

		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [Path.GetTempPath()],

			transport: StartedOn(
				port,
				"--capabilities",
				CapabilitiesArgument,
				"--log-file",
				logFile,
				"--request-after-initialized",
				"razor/provideDynamicFileInfo",
				"""{"document":"file:///a.razor"}"""
			),

			hooks,
			options: Options()
		);

		try
		{
			Assert.IsTrue(
				(
					await client
						.EnsureStartedAsync(CancellationToken.None)
						.WaitAsync(TimeSpan.FromSeconds(60), TestContext.CancellationToken)
						.ConfigureAwait(false)
				).Succeeded
			);

			// The answer reaches the server on the socket, which logs the response it read.
			await TestPolling
				.UntilAsync(
					() => ReadLog(logFile).Contains("from-the-host", StringComparison.Ordinal),
					TimeSpan.FromSeconds(30),
					"Expected the server to log the answer of the host. Log file: " + ReadLog(logFile)
				)
				.ConfigureAwait(false);

			Assert.AreEqual("file:///a.razor", received?.GetProperty("document").GetString());
		}
		finally
		{
			await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken).ConfigureAwait(false);
			File.Delete(logFile);
		}
	}

	// The server appends to the log while the test reads it, so the read leaves the file open to writers.
	private static string ReadLog(string path)
	{
		if (!File.Exists(path))
			return string.Empty;

		using var stream = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.ReadWrite | FileShare.Delete);
		using var reader = new StreamReader(stream);

		return reader.ReadToEnd();
	}

	private static LanguageServerClientOptions Options()
	{
		return LanguageServerClientOptions.Default with
		{
			InitializeRequestTimeout = TimeSpan.FromSeconds(30),
			ShutdownRequestTimeout = TimeSpan.FromSeconds(10),
		};
	}

	// The transport starts the fake server and waits for it to listen on the port, which the arguments name.
	private static TcpLanguageServerTransport StartedOn(int port, params string[] extraArguments)
	{
		return TcpLanguageServerTransport.Launch(
			"dotnet",
			port,
			new LanguageServerLaunchOptions { ServerArguments = TcpLanguageServerTransportTests.FakeServerArguments(port, extraArguments) }
		);
	}
}
