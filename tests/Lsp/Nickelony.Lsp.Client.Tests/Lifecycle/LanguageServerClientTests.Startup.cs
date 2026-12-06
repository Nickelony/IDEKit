using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private const string ReadyCapabilitiesJson = """
		{
		  "capabilities": {
		    "textDocumentSync": 2,
		    "referencesProvider": true
		  }
		}
		""";

	/// <summary>
	/// One connection of a scripted transport: what the client wrote to it, and the stream the test pushes the server's
	/// frames into.
	/// </summary>
	private sealed class ScriptedStartupAttempt
	{
		private readonly object _shutdownGate = new();

		private bool _shutdownAnswered;

		public required RecordingStream Recording { get; init; }
		public required ScriptedServerFrameStream Responses { get; init; }

		/// <summary>
		/// Answers the first <c>shutdown</c> request the client has written with a <see langword="null"/> result,
		/// as a server that stops cleanly does.
		/// </summary>
		public void AnswerShutdown()
		{
			lock (_shutdownGate)
			{
				if (_shutdownAnswered)
					return;

				foreach ((string? method, string bodyJson) in JsonRpcFrameTestHelpers.ExtractWrittenMessages(Recording.GetWrittenText()))
				{
					if (method != "shutdown")
						continue;

					using var document = JsonDocument.Parse(bodyJson);

					Responses.Push(
						JsonRpcFrameTestHelpers.BuildResultResponse(document.RootElement.GetProperty("id").GetInt32(), resultJson: "null")
					);

					_shutdownAnswered = true;

					return;
				}
			}
		}
	}

	private static LanguageServerClient CreateScriptedStartupClient(
		List<ScriptedStartupAttempt> attempts,
		LanguageServerClientOptions? options = null,
		Func<CancellationToken, Task>? beforeInitializeRequest = null,
		ILogger? logger = null,
		LanguageServerClientHooks? hooks = null,
		LanguageServerClientTestHooks? testHooks = null,
		Func<long, bool>? serverMessageGate = null,
		IReadOnlyList<string>? workspaceRootFolderPaths = null,
		bool answerShutdown = true,
		Func<ScriptedStartupAttempt, ILanguageServerConnection>? connect = null
	)
	{
		if (beforeInitializeRequest is not null)
		{
			if (testHooks is not null)
				throw new ArgumentException("Pass the initialize hook inside the test hooks, not beside them.", nameof(beforeInitializeRequest));

			testHooks = new LanguageServerClientTestHooks { BeforeInitializeRequest = beforeInitializeRequest };
		}

		return new LanguageServerClient(
			workspaceRootFolderPaths: workspaceRootFolderPaths ?? [TestPaths.Root],
			transport: new ScriptedLanguageServerTransport(attempts, answerShutdown, connect),
			hooks,
			options: options ?? s_defaultClientOptions,
			logger,
			testHooks,
			serverMessageGate
		);
	}

	/// <summary>
	/// Produces one scripted startup attempt per connection: the connection reads from a stream of the server's frames
	/// and records everything the client writes to it.
	/// </summary>
	private sealed class ScriptedLanguageServerTransport : ILanguageServerTransport
	{
		private readonly List<ScriptedStartupAttempt> _attempts;
		private readonly bool _answerShutdown;
		private readonly Func<ScriptedStartupAttempt, ILanguageServerConnection>? _connect;

		/// <param name="attempts">The attempt list each connection is appended to.</param>
		/// <param name="answerShutdown">
		/// Whether the scripted server answers the client's <c>shutdown</c> request at once.
		/// </param>
		/// <param name="connect">
		/// Builds the connection of an attempt, or <see langword="null"/> for a connection over the attempt's
		/// own streams.
		/// </param>
		public ScriptedLanguageServerTransport(
			List<ScriptedStartupAttempt> attempts,
			bool answerShutdown = true,
			Func<ScriptedStartupAttempt, ILanguageServerConnection>? connect = null
		)
		{
			_attempts = attempts;
			_answerShutdown = answerShutdown;
			_connect = connect;
		}

		/// <inheritdoc/>
		public Task<ILanguageServerConnection> ConnectAsync(LanguageServerConnectRequest request, CancellationToken cancellationToken)
		{
			var attempt = new ScriptedStartupAttempt { Recording = new RecordingStream(), Responses = new ScriptedServerFrameStream() };

			if (_answerShutdown)
				attempt.Recording.Written = attempt.AnswerShutdown;

			ILanguageServerConnection connection =
				_connect?.Invoke(attempt) ?? new RecordingLanguageServerConnection(attempt.Responses, attempt.Recording);

			_attempts.Add(attempt);

			return Task.FromResult(connection);
		}
	}

	private static async Task<ScriptedStartupAttempt> CompleteScriptedStartupAsync(
		Task<LanguageServerStartupResult> startTask,
		List<ScriptedStartupAttempt> attempts,
		int attemptIndex,
		string initializeResultJson
	)
	{
		await TestPolling
			.UntilAsync(
				() => attempts.Count > attemptIndex,
				TestPolling.DefaultTimeout,
				"Timed out waiting for the scripted startup attempt to begin."
			)
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[attemptIndex];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, initializeResultJson));

		Assert.IsTrue((await startTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false)).Succeeded);

		return attempt;
	}

	/// <summary>
	/// Completes one scripted startup attempt with a capability payload that never satisfies the client, so the attempt
	/// fails and the client stays not ready.
	/// </summary>
	/// <param name="startTask">The startup task for the attempt.</param>
	/// <param name="attempts">The attempt list the scripted transport appends to.</param>
	/// <param name="attemptIndex">The zero-based index of the attempt that must fail.</param>
	/// <returns>The failed attempt.</returns>
	private static async Task<ScriptedStartupAttempt> FailScriptedStartupAsync(
		Task<LanguageServerStartupResult> startTask,
		List<ScriptedStartupAttempt> attempts,
		int attemptIndex
	)
	{
		await TestPolling
			.UntilAsync(() => attempts.Count > attemptIndex, TimeSpan.FromSeconds(5), "The scripted startup attempt should begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[attemptIndex];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		// The empty capability object advertises no text-document synchronization, so the default requirement
		// fails the handshake.
		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, """{ "capabilities": { } }"""));

		Assert.IsFalse((await startTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false)).Succeeded);

		return attempt;
	}

	/// <summary>
	/// A client that started through a scripted transport, so a test begins from the state a host reaches:
	/// the handshake completed, or the start is parked before its initialize request with the session attached
	/// and the client not ready.
	/// </summary>
	/// <remarks>
	/// The server of every connection is a stream that the test pushes frames into, and its answer to the client's
	/// <c>shutdown</c> request is immediate unless the test asks otherwise, so disposing the client does not wait
	/// out the shutdown timeout.
	/// </remarks>
	private sealed class ScriptedClient : IAsyncDisposable
	{
		private readonly TaskCompletionSource? _release;

		private ScriptedClient(
			LanguageServerClient client,
			List<ScriptedStartupAttempt> attempts,
			Task<LanguageServerStartupResult> startTask,
			TaskCompletionSource? release
		)
		{
			Client = client;
			StartTask = startTask;
			Attempts = attempts;

			_release = release;
		}

		/// <summary>The client under test.</summary>
		internal LanguageServerClient Client { get; }

		/// <summary>
		/// The start that produced the client: finished for a client that is ready, and pending for a parked one.
		/// </summary>
		internal Task<LanguageServerStartupResult> StartTask { get; private set; }

		/// <summary>
		/// The server of the connection that the client currently holds, which is the latest one the transport opened.
		/// </summary>
		internal ScriptedStartupAttempt Server => Attempts[^1];

		/// <summary>The servers of every connection the transport opened, in order.</summary>
		internal List<ScriptedStartupAttempt> Attempts { get; }

		/// <summary>The active session of the client.</summary>
		internal ConnectionSession Session =>
			Client.Composition.State.ActiveSession ?? throw new InvalidOperationException("The client has no active session.");

		/// <summary>The connection generation that the client publishes.</summary>
		internal long Generation => Client.ConnectionGeneration;

		/// <summary>Starts a client and completes its handshake with the given initialize result.</summary>
		/// <returns>The client, ready and connected to the server of its first connection.</returns>
		internal static async Task<ScriptedClient> StartAsync(
			LanguageServerClientOptions? options = null,
			string initializeResultJson = ReadyCapabilitiesJson,
			ILogger? logger = null,
			LanguageServerClientHooks? hooks = null,
			Func<long, bool>? serverMessageGate = null,
			LanguageServerClientTestHooks? testHooks = null,
			IReadOnlyList<string>? workspaceRootFolderPaths = null,
			bool answerShutdown = true,
			Func<ScriptedStartupAttempt, ILanguageServerConnection>? connect = null
		)
		{
			var attempts = new List<ScriptedStartupAttempt>();

			LanguageServerClient client = CreateScriptedStartupClient(
				attempts,
				options,
				beforeInitializeRequest: null,
				logger,
				hooks,
				testHooks,
				serverMessageGate,
				workspaceRootFolderPaths,
				answerShutdown,
				connect
			);

			Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

			try
			{
				await CompleteScriptedStartupAsync(startTask, attempts, attemptIndex: 0, initializeResultJson).ConfigureAwait(false);
			}
			catch
			{
				await client.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			return new ScriptedClient(client, attempts, startTask, release: null);
		}

		/// <summary>
		/// Starts a client and parks the start before its initialize request, so the session is attached and the client
		/// is not ready.
		/// </summary>
		/// <param name="options">The client options, or <see langword="null"/> for the shared test options.</param>
		/// <returns>
		/// The client, with its start pending until <see cref="CompleteStartAsync"/> or disposal ends it.
		/// </returns>
		internal static async Task<ScriptedClient> StartParkedAsync(LanguageServerClientOptions? options = null)
		{
			var attempts = new List<ScriptedStartupAttempt>();
			var parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			LanguageServerClient client = CreateScriptedStartupClient(
				attempts,
				options,

				beforeInitializeRequest: async cancellationToken =>
				{
					parked.TrySetResult();
					await release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
				}
			);

			Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

			try
			{
				await parked.Task.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);
			}
			catch
			{
				await client.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			return new ScriptedClient(client, attempts, startTask, release);
		}

		/// <summary>
		/// Lets a parked start send its initialize request and completes the handshake with the given result.
		/// </summary>
		/// <param name="initializeResultJson">
		/// The raw JSON of the initialize result that the server answers with.
		/// </param>
		/// <returns>The result of the start.</returns>
		internal async Task<LanguageServerStartupResult> CompleteStartAsync(string initializeResultJson = ReadyCapabilitiesJson)
		{
			_release?.TrySetResult();

			int requestId = await WaitForRequestIdAsync(Server.Recording).ConfigureAwait(false);

			Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, initializeResultJson));

			return await StartTask.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);
		}

		/// <summary>
		/// Marks the current connection unhealthy,
		/// unless it already is, and starts the client again, which opens the next connection and completes
		/// its handshake.
		/// </summary>
		/// <param name="initializeResultJson">
		/// The raw JSON of the initialize result that the server of the new connection answers with.
		/// </param>
		internal async Task RestartAsync(string initializeResultJson = ReadyCapabilitiesJson)
		{
			Client.TryMarkConnectionUnhealthy(Client.ConnectionGeneration);

			Assert.IsFalse(Client.IsReady);

			int attemptIndex = Attempts.Count;

			StartTask = Client.EnsureStartedAsync(CancellationToken.None);

			await CompleteScriptedStartupAsync(StartTask, Attempts, attemptIndex, initializeResultJson).ConfigureAwait(false);
		}

		/// <summary>Disposes the client, which ends a parked start.</summary>
		public async ValueTask DisposeAsync()
		{
			await Client.DisposeAsync().ConfigureAwait(false);

			try
			{
				await StartTask.ConfigureAwait(false);
			}
			catch (OperationCanceledException) { }
		}
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithScriptedTransport_CompletesHandshakeAndBecomesReady()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		ScriptedStartupAttempt attempt = await CompleteScriptedStartupAsync(
				startTask,
				attempts,
				attemptIndex: 0,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(1L, client.ConnectionGeneration);
		Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsReferences);

		// The scripted connection records writes asynchronously; wait for the settings push to reach the
		// recorder before pinning the sequence (same synchronization as the handshake test).
		await TestPolling
			.UntilAsync(
				() => attempt.Recording.GetWrittenText().Contains("workspace/didChangeConfiguration", StringComparison.Ordinal),
				TimeSpan.FromSeconds(5),
				"The handshake should push the settings notification after initialization completes."
			)
			.ConfigureAwait(false);

		// The full handshake sequence must reach the server in this exact order.
		List<(string? Method, string BodyJson)> writtenMessages = JsonRpcFrameTestHelpers.ExtractWrittenMessages(attempt.Recording.GetWrittenText());

		Assert.AreSequenceEqual(
			["initialize", "initialized", "workspace/didChangeConfiguration"],
			[.. writtenMessages.Where(message => message.Method is not null).Select(message => message.Method!)]
		);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheSessionIsInvalidatedDuringHandshake_ReturnsFalseWithoutBecomingReady()
	{
		List<ScriptedStartupAttempt> attempts = [];
		bool invalidated = false;
		LanguageServerClient? client = null;

		try
		{
			client = CreateScriptedStartupClient(
				attempts,
				options: null,

				beforeInitializeRequest: _ =>
				{
					invalidated = true;
					Assert.IsTrue(client!.TryMarkConnectionUnhealthy(client.ConnectionGeneration));

					return Task.CompletedTask;
				}
			);

			Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

			await TestPolling
				.UntilAsync(() => attempts.Count > 0, TestPolling.DefaultTimeout, "Timed out waiting for the scripted startup attempt to begin.")
				.ConfigureAwait(false);

			ScriptedStartupAttempt attempt = attempts[0];
			int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

			attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, ReadyCapabilitiesJson));

			Assert.IsFalse((await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false)).Succeeded);
			Assert.IsTrue(invalidated);
			Assert.IsFalse(client.IsReady);
			Assert.AreEqual(0L, client.ConnectionGeneration);
		}
		finally
		{
			client?.Dispose();
		}
	}

	[TestMethod]
	public async Task EnsureStartedAsync_AfterConnectionInvalidation_RestartsWithNewSessionAndReopensReady()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> firstStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(startTask: firstStartTask, attempts, attemptIndex: 0, initializeResultJson: ReadyCapabilitiesJson)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(1L, client.ConnectionGeneration);

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(client.ConnectionGeneration));
		Assert.IsFalse(client.IsReady);

		Task<LanguageServerStartupResult> restartTask = client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(startTask: restartTask, attempts, attemptIndex: 1, initializeResultJson: ReadyCapabilitiesJson)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(2L, client.ConnectionGeneration);
		Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);

		// Both scripted sessions received an initialize request; only the new one may still accept requests.
		Assert.AreEqual(1, CountSentMethods(attempts[0].Recording.GetWrittenText(), "initialize"));
		Assert.AreEqual(1, CountSentMethods(attempts[1].Recording.GetWrittenText(), "initialize"));
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenSyncIsNotRequired_AcceptsServerWithoutTextSynchronization()
	{
		List<ScriptedStartupAttempt> attempts = [];

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			RequireTextDocumentSynchronization = false,
			ShutdownRequestTimeout = TimeSpan.FromMilliseconds(1500),
			DisposeWaitTimeout = TimeSpan.FromMilliseconds(2000),
		};

		using LanguageServerClient client = CreateScriptedStartupClient(attempts, options);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(startTask, attempts, attemptIndex: 0, initializeResultJson: """{ "capabilities": { } }""")
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenServerAdvertisesNoSyncAndSyncIsRequired_FailsStartup()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count > 0, TimeSpan.FromSeconds(5), "The scripted startup attempt should begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, """{ "capabilities": { "textDocumentSync": 0 } }"""));

		Assert.IsFalse((await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false)).Succeeded);
		Assert.IsFalse(client.IsReady);
		Assert.IsNull(client.Composition.State.ActiveSession);
	}

	[TestMethod]
	public async Task CaptureServerCapabilitiesForGeneration_AfterConnectionInvalidation_DoesNotRepublishCapabilities()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		InitializeResponse initializeResponse = DeserializeInitializeResponse(ReadyCapabilitiesJson);

		CaptureServerCapabilities(client, initializeResponse);

		Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsReferences);

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(client.ConnectionGeneration));
		Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);

		// A late initialize completion for the invalidated generation must not restore the capabilities.
		CaptureServerCapabilities(client, initializeResponse);

		Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsReferences);
	}

	[TestMethod]
	public async Task DiagnosticsCoalescer_DropsPayloadsQueuedBeforeConnectionInvalidation()
	{
		// The running coalescer judges a queued payload with the gate of the connection state, and this gate holds the judgment until the test
		// has invalidated the connection, so the payload is deterministically queued before the invalidation and judged after it.
		using var judgmentReleased = new ManualResetEventSlim(initialState: true);
		LanguageServerClient? startedClient = null;

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(serverMessageGate: generation =>
			{
				judgmentReleased.Wait(TestPolling.DefaultTimeout);
				return startedClient?.Composition.State.CanAcceptServerMessagesForGeneration(generation) ?? false;
			})
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		int publishedCount = 0;

		startedClient = client;
		judgmentReleased.Reset();

		client.DiagnosticsPublished += (_, _) => publishedCount++;

		client.Composition.Router.QueueDiagnosticsPublished(
			scripted.Generation,
			CreateDiagnosticsParameters(TestUris.FileUri("queued.ext"), "Queued warning.")
		);

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(scripted.Generation));

		judgmentReleased.Set();

		await TestPolling
			.UntilAsync(() => client.Composition.Router.IsDrained, TestPolling.DefaultTimeout, "The router should deliver every queued payload.")
			.ConfigureAwait(false);

		// A payload accepted before invalidation must not reach subscribers after the connection was marked unavailable.
		Assert.AreEqual(0, publishedCount);
	}

	private static int CountSentMethods(string writtenText, string method)
	{
		int count = 0;

		foreach ((string? Method, string BodyJson) message in JsonRpcFrameTestHelpers.ExtractWrittenMessages(writtenText))
		{
			if (string.Equals(message.Method, method, StringComparison.Ordinal))
				count++;
		}

		return count;
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheServerNeverAnswersInitialize_CompletesWithinTheConfiguredTimeout()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(
			attempts,

			LanguageServerClientOptions.Default with
			{
				InitializeRequestTimeout = TimeSpan.FromMilliseconds(200),
			}
		);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		// The scripted server answers nothing, so the configured initialization timeout is the only bound on the
		// startup attempt; the bounded wait fails red with a timeout instead of blocking forever when the
		// initialize request stops honoring it.
		LanguageServerStartupResult result = await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsFalse(client.IsReady);

		TimeoutException timeout = Assert.IsInstanceOfType<TimeoutException>(result.Exception);

		Assert.Contains("initialize", timeout.Message);
		Assert.IsInstanceOfType<OperationCanceledException>(timeout.InnerException);
	}

	[TestMethod]
	[DataRow(-32001, "The server is not ready.", DisplayName = "An error answer")]
	[DataRow(-32601, "Method not found.", DisplayName = "The method-not-found answer")]
	public async Task EnsureStartedAsync_WhenTheServerAnswersInitializeWithAnError_CarriesAResponseErrorWithItsCodeAndMessage(
		int errorCode,
		string message
	)
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count == 1, TimeSpan.FromSeconds(5), "The scripted startup attempt should begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildErrorResponse(requestId, errorCode, message));

		LanguageServerStartupResult result = await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsFalse(client.IsReady);

		LanguageServerResponseErrorException rejection = Assert.IsInstanceOfType<LanguageServerResponseErrorException>(result.Exception);

		Assert.AreEqual(errorCode, rejection.ErrorCode);
		Assert.Contains(message, rejection.Message);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheServerAnswersInitializeWithRequestCancelled_CarriesAResponseErrorAndNoCancellation()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count == 1, TimeSpan.FromSeconds(5), "The scripted startup attempt should begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildErrorResponse(requestId, -32800, "The request was canceled."));

		LanguageServerStartupResult result = await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);

		// The cancellation type stays the one of a cancel that the caller asked for, so the answer of the server is no cancellation.
		LanguageServerResponseErrorException rejection = Assert.IsInstanceOfType<LanguageServerResponseErrorException>(result.Exception);

		Assert.AreEqual(-32800, rejection.ErrorCode);
		Assert.IsInstanceOfType<OperationCanceledException>(rejection.InnerException);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithConcurrentCallers_StartsOneConnectionAndReportsReadyForBoth()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> firstStartTask = client.EnsureStartedAsync(CancellationToken.None);

		// The first caller holds the startup gate by the time the scripted attempt exists, so the second caller is
		// deterministically queued behind it rather than racing the transport connect.
		await TestPolling
			.UntilAsync(() => attempts.Count == 1, TimeSpan.FromSeconds(5), "The first scripted attempt should begin.")
			.ConfigureAwait(false);

		Task<LanguageServerStartupResult> secondStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(startTask: firstStartTask, attempts, attemptIndex: 0, initializeResultJson: ReadyCapabilitiesJson)
			.ConfigureAwait(false);

		// The queued caller observes the ready session the first caller published instead of opening a second
		// connection, so exactly one initialize request reaches the server.
		LanguageServerStartupResult secondResult = await secondStartTask
			.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(secondResult.Succeeded);
		Assert.IsNull(secondResult.Exception);
		Assert.HasCount(1, attempts);
		Assert.AreEqual(1L, client.ConnectionGeneration);
		Assert.AreEqual(1, CountSentMethods(attempts[0].Recording.GetWrittenText(), "initialize"));
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenAWaitingCallerIsCanceled_KeepsTheStartThatOtherCallersAreRunning()
	{
		List<ScriptedStartupAttempt> attempts = [];

		var gateReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		using LanguageServerClient client = CreateScriptedStartupClient(
			attempts,

			beforeInitializeRequest: async _ =>
			{
				gateReached.TrySetResult();
				await releaseGate.Task.ConfigureAwait(false);
			}
		);

		// The first caller holds the startup gate and is parked before the initialize request, with its session already active.
		Task<LanguageServerStartupResult> firstStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await gateReached.Task.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);

		Task<LanguageServerStartupResult> keptWaiterStartTask = client.EnsureStartedAsync(CancellationToken.None);

		using var cancelWaiter = new CancellationTokenSource();
		Task<LanguageServerStartupResult> canceledWaiterStartTask = client.EnsureStartedAsync(cancelWaiter.Token);

		Assert.IsFalse(canceledWaiterStartTask.IsCompleted, "The second caller must be waiting at the startup gate.");

		await cancelWaiter.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => canceledWaiterStartTask).ConfigureAwait(false);

		releaseGate.SetResult();

		await CompleteScriptedStartupAsync(startTask: firstStartTask, attempts, attemptIndex: 0, initializeResultJson: ReadyCapabilitiesJson)
			.ConfigureAwait(false);

		LanguageServerStartupResult keptResult = await keptWaiterStartTask.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);

		Assert.IsTrue(keptResult.Succeeded);
		Assert.IsNull(keptResult.Exception);
		Assert.IsTrue(client.IsReady);
		Assert.HasCount(1, attempts);
		Assert.AreEqual(1L, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_AfterAFailedAttempt_RetriesWithAFreshSessionAndBecomesReady()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		await FailScriptedStartupAsync(client.EnsureStartedAsync(CancellationToken.None), attempts, 0).ConfigureAwait(false);

		Assert.IsFalse(client.IsReady);

		// A failed attempt must not latch the client: the next call drives a fresh session over a new connection.
		await CompleteScriptedStartupAsync(
				startTask: client.EnsureStartedAsync(CancellationToken.None),
				attempts,
				attemptIndex: 1,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.HasCount(2, attempts);
		Assert.AreEqual(1, CountSentMethods(attempts[0].Recording.GetWrittenText(), "initialize"));
		Assert.AreEqual(1, CountSentMethods(attempts[1].Recording.GetWrittenText(), "initialize"));
	}

	[TestMethod]
	public async Task EnsureStartedAsync_AfterAFailedAttempt_ReportsNoFailureForTheNextSuccessfulAttempt()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> failedStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await FailScriptedStartupAsync(failedStartTask, attempts, 0).ConfigureAwait(false);

		LanguageServerStartupResult failedResult = await failedStartTask.ConfigureAwait(false);

		Assert.IsNotNull(failedResult.Exception);

		Task<LanguageServerStartupResult> retryStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await CompleteScriptedStartupAsync(startTask: retryStartTask, attempts, attemptIndex: 1, initializeResultJson: ReadyCapabilitiesJson)
			.ConfigureAwait(false);

		// A result reports its own call, so the successful retry carries no failure and the failed result keeps its own.
		Assert.IsNull((await retryStartTask.ConfigureAwait(false)).Exception);
		Assert.IsNotNull(failedResult.Exception);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTwoCallersStartsFailDifferently_EachCallerSeesItsOwnFailure()
	{
		var firstFailure = new InvalidOperationException("The first attempt failed.");
		var secondFailure = new IOException("The second attempt failed.");
		var firstConnectReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var releaseFirstConnect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		int connectCount = 0;

		var transport = new RecordingLanguageServerTransport(
			async (_, _) =>
			{
				if (Interlocked.Increment(ref connectCount) != 1)
					throw secondFailure;

				firstConnectReached.SetResult();
				await releaseFirstConnect.Task.ConfigureAwait(false);

				throw firstFailure;
			}
		);

		using var client = new LanguageServerClient(
			workspaceRootFolderPaths: [TestPaths.Root],
			transport,
			hooks: null,
			options: s_defaultClientOptions
		);

		Task<LanguageServerStartupResult> firstStartTask = client.EnsureStartedAsync(CancellationToken.None);

		await firstConnectReached.Task.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);

		// The first caller holds the startup gate while it connects, so the second caller queues behind it.
		Task<LanguageServerStartupResult> secondStartTask = client.EnsureStartedAsync(CancellationToken.None);

		Assert.IsFalse(secondStartTask.IsCompleted, "The second caller must be waiting at the startup gate.");

		releaseFirstConnect.SetResult();

		LanguageServerStartupResult firstResult = await firstStartTask.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);
		LanguageServerStartupResult secondResult = await secondStartTask.WaitAsync(TestPolling.DefaultTimeout).ConfigureAwait(false);

		// A caller that waited behind a failed start makes its own attempt and reports that attempt's failure, not the earlier one.
		Assert.IsFalse(firstResult.Succeeded);
		Assert.AreSame(firstFailure, firstResult.Exception);
		Assert.IsFalse(secondResult.Succeeded);
		Assert.AreSame(secondFailure, secondResult.Exception);
		Assert.AreEqual(2, transport.ConnectCount);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_OnRestart_PushesTheConfigurationToTheNewSession()
	{
		List<ScriptedStartupAttempt> attempts = [];

		using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		await CompleteScriptedStartupAsync(
				startTask: client.EnsureStartedAsync(CancellationToken.None),
				attempts,
				attemptIndex: 0,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(client.ConnectionGeneration));

		await CompleteScriptedStartupAsync(
				startTask: client.EnsureStartedAsync(CancellationToken.None),
				attempts,
				attemptIndex: 1,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		// Each session owns its own handshake, so the restarted session must receive the initialize pair and the
		// settings push again instead of reusing the first session's push.
		await TestPolling
			.UntilAsync(
				() => attempts[1].Recording.GetWrittenText().Contains("workspace/didChangeConfiguration", StringComparison.Ordinal),
				TimeSpan.FromSeconds(5),
				"The restarted session should receive the settings push."
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(
			["initialize", "initialized", "workspace/didChangeConfiguration"],

			[
				.. JsonRpcFrameTestHelpers
					.ExtractWrittenMessages(attempts[1].Recording.GetWrittenText())
					.Where(message => message.Method is not null)
					.Select(message => message.Method!),
			]
		);
	}
}
