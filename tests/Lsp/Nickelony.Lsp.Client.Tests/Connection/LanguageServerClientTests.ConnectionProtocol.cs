using System.Text.Json;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task SendNotificationAsync_CompletesAfterLocalDispatchEvenWhenConnectionWriteRemainsBlocked()
	{
		GatedForwardingWriteStream? createdWriteStream = null;

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(connect: attempt =>
			{
				createdWriteStream = new GatedForwardingWriteStream(attempt.Recording);
				return new RecordingLanguageServerConnection(attempt.Responses, createdWriteStream);
			})
			.ConfigureAwait(false);

		using GatedForwardingWriteStream blockingWriteStream =
			createdWriteStream ?? throw new InvalidOperationException("The transport created no write stream.");

		LanguageServerClient client = scripted.Client;
		using var cancellationSource = new CancellationTokenSource();

		blockingWriteStream.Block();

		Task notificationTask = client.SendNotificationAsync(
			"workspace/didChangeConfiguration",
			new { settings = new { } },
			cancellationSource.Token
		);

		try
		{
			// The local dispatch must complete without waiting for the blocked connection write; the upper bound
			// only fails red when the notification never completes.
			await notificationTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

			// The dispatch completed even though the connection write is still parked on the blocked stream: the
			// write was attempted, and the notification task settled before the write could complete.
			Task writeStarted = await Task.WhenAny(
					blockingWriteStream.WriteStarted,
					Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken)
				)
				.ConfigureAwait(false);

			Assert.AreSame(blockingWriteStream.WriteStarted, writeStarted, "The connection write must have been attempted.");
			Assert.IsTrue(notificationTask.IsCompleted, "The local dispatch must complete before the blocked connection write.");

			// Canceling the token after the local dispatch completed must not turn the completed send into a failure.
			cancellationSource.Cancel();
		}
		finally
		{
			// Release the blocked write so the abandoned JSON-RPC write can complete before the session is disposed.
			blockingWriteStream.Release();
		}
	}

	[TestMethod]
	public async Task SendNotificationAsync_WhenClientIsNotReady_ThrowsConnectionUnavailableException()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Assert.IsFalse(client.IsReady);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendNotificationAsync("workspace/didChangeConfiguration", new { settings = new { } }, CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendNotificationAsync_WhenPayloadSerializationFails_DoesNotInvalidateConnection()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		var cyclicPayload = new Dictionary<string, object>();
		cyclicPayload["self"] = cyclicPayload;

		Exception? observedException = null;

		try
		{
			await client.SendNotificationAsync("workspace/didChangeWatchedFiles", cyclicPayload, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not UnitTestAssertException)
		{
			observedException = exception;
		}

		Assert.IsNotNull(observedException, "Expected the notification serialization to fail.");
		Assert.IsFalse(observedException is LanguageServerConnectionUnavailableException);
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenClientIsNotReady_ThrowsConnectionUnavailableException()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Assert.IsFalse(client.IsReady);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendRequestAsync<JsonElement>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenActiveConnectionFails_LogsRequestFailureWithGeneration()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long activeGeneration = scripted.Generation;

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		Task completedTask = await Task.WhenAny(requestTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(requestTask, completedTask);

		scripted.Session.JsonRpc!.Dispose();

		await Assert.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(() => requestTask).ConfigureAwait(false);
		Assert.IsFalse(client.IsReady);

		Assert.Contains(
			log =>
				log.Contains("request", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("workspace/configuration", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("failed", StringComparison.OrdinalIgnoreCase)
				&& log.Contains($"generation {activeGeneration}", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenActiveConnectionFails_ThrowsUnavailableAndRaisesConnectionUnavailable()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession session = scripted.Session;

		long raisedGeneration = 0;
		client.ConnectionUnavailable += (_, eventArgs) => Interlocked.Exchange(ref raisedGeneration, eventArgs.ConnectionGeneration);

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		Task completedTask = await Task.WhenAny(requestTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(requestTask, completedTask);

		// A locally disposed connection is treated as an expected shutdown and does not raise the event,
		// so simulate a genuine connection failure the way the connection session supervisor reports one. The failed-session
		// teardown runs in the background and may clear the session's JSON-RPC instance first, so the instance is
		// captured up front and disposed explicitly (JSON-RPC disposal is idempotent).
		JsonRpc jsonRpc = session.JsonRpc!;

		client.Composition.Supervisor.HandleJsonRpcDisconnected(
			session,
			new JsonRpcDisconnectedEventArgs("active connection failed", DisconnectedReason.StreamError)
		);

		jsonRpc.Dispose();

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () => await requestTask.ConfigureAwait(false))
			.ConfigureAwait(false);

		Assert.AreEqual(session.ConnectionGeneration, Interlocked.Read(ref raisedGeneration));
		Assert.IsFalse(client.IsReady);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenServerReturnsJsonRpcError_ThrowsResponseErrorExceptionAndKeepsConnectionReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "workspace/configuration").ConfigureAwait(false);
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildErrorResponse(requestId, -32000, "Simulated request failure."));

		LanguageServerResponseErrorException? observedException = null;

		try
		{
			await requestTask.ConfigureAwait(false);
		}
		catch (LanguageServerResponseErrorException exception)
		{
			observedException = exception;
		}

		Assert.IsNotNull(observedException, "Expected the JSON-RPC request to fail with a rejection.");
		Assert.AreEqual(-32000, observedException.ErrorCode);
		Assert.IsTrue(observedException.Message.Contains("Simulated request failure.", StringComparison.Ordinal), observedException.Message);
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenTheAnswerDoesNotReadAsTheResultType_ThrowsJsonExceptionAndKeepsConnectionReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<int> requestTask = client.SendRequestAsync<int>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "workspace/configuration").ConfigureAwait(false);
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "\"not a number\""));

		await Assert.ThrowsAsync<JsonException>(async () => await requestTask.ConfigureAwait(false)).ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenTheParametersDoNotSerialize_ThrowsJsonExceptionAndKeepsConnectionReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		var cycle = new List<object>();
		cycle.Add(cycle);

		await Assert
			.ThrowsAsync<JsonException>(async () =>
				await client.SendRequestAsync<JsonElement>("workspace/configuration", new { Cycle = cycle }, CancellationToken.None).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenTheAnswerIsJsonNull_ReadsAsTheDefaultOfTheResultType()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<string?> requestTask = client.SendRequestAsync<string?>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "workspace/configuration").ConfigureAwait(false);
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "null"));

		Assert.IsNull(await requestTask.ConfigureAwait(false));
		Assert.IsTrue(client.IsReady);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenTheAnswerIsJsonNullAndTheResultIsANonNullableValueType_ThrowsJsonExceptionAndKeepsConnectionReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<int> requestTask = client.SendRequestAsync<int>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "workspace/configuration").ConfigureAwait(false);
		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "null"));

		await Assert.ThrowsAsync<JsonException>(async () => await requestTask.ConfigureAwait(false)).ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task SendNotificationAsync_WhenStartupHandshakeIsInProgress_ThrowsConnectionUnavailableException()
	{
		var sessionActivated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var startupCancellation = new CancellationTokenSource();

		await using var client = new LanguageServerClient(
			workspaceRootFolderPaths: [TestPaths.Root],
			transport: new StdioLanguageServerTransport(Path.Combine(Environment.SystemDirectory, "cmd.exe")),
			hooks: null,
			options: s_defaultClientOptions,
			logger: null,

			testHooks: new LanguageServerClientTestHooks
			{
				SessionActivated = cancellationToken => WaitForStartupCancellationAsync(sessionActivated, cancellationToken),
			}
		);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(startupCancellation.Token);

		await sessionActivated.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendNotificationAsync("workspace/didChangeConfiguration", new { settings = new { } }, CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		startupCancellation.Cancel();

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(async () => await startTask.ConfigureAwait(false)).ConfigureAwait(false);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task SendRequestAsync_WhenStartupHandshakeIsInProgress_ThrowsConnectionUnavailableException()
	{
		var sessionActivated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var startupCancellation = new CancellationTokenSource();

		await using var client = new LanguageServerClient(
			workspaceRootFolderPaths: [TestPaths.Root],
			transport: new StdioLanguageServerTransport(Path.Combine(Environment.SystemDirectory, "cmd.exe")),
			hooks: null,
			options: s_defaultClientOptions,
			logger: null,

			testHooks: new LanguageServerClientTestHooks
			{
				SessionActivated = cancellationToken => WaitForStartupCancellationAsync(sessionActivated, cancellationToken),
			}
		);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(startupCancellation.Token);

		await sessionActivated.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client
					.SendRequestAsync<JsonElement>("workspace/configuration", new WorkspaceConfigurationParams([]), CancellationToken.None)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		startupCancellation.Cancel();

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(async () => await startTask.ConfigureAwait(false)).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenConnectionGenerationIsReplacedBeforeSuccessfulResponse_FailsWithConnectionSupersededException()
	{
		await AssertRequestAnsweredAfterTheConnectionWasReplacedFailsAsSupersededAsync(requestId =>
				JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "{\"value\":1}")
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenConnectionGenerationIsReplacedBeforeErrorResponse_FailsWithConnectionSupersededException()
	{
		// A rejection from a superseded connection generation is discarded like a superseded result, so a host never
		// surfaces a stale server outcome for a request that belongs to a replaced connection.
		await AssertRequestAnsweredAfterTheConnectionWasReplacedFailsAsSupersededAsync(requestId =>
				JsonRpcFrameTestHelpers.BuildErrorResponse(requestId, -32000, "Simulated superseded rejection.")
			)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Replaces the connection of a client while a request is in flight on it, answers the request from the replaced
	/// connection while the client tears that connection down, and asserts that the request fails as superseded.
	/// </summary>
	/// <param name="buildResponse">Builds the frame that answers the in-flight request from its id.</param>
	private static async Task AssertRequestAnsweredAfterTheConnectionWasReplacedFailsAsSupersededAsync(Func<int, string> buildResponse)
	{
		// The teardown of the replaced connection waits for the unanswered shutdown request, which is the window in which the old
		// server still answers; the budget only needs to outlast the push below.
		LanguageServerClientOptions options = s_defaultClientOptions with
		{
			ShutdownRequestTimeout = TimeSpan.FromMilliseconds(500),
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(options, answerShutdown: false).ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ScriptedStartupAttempt replacedServer = scripted.Server;

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(replacedServer.Recording, "workspace/configuration").ConfigureAwait(false);

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(client.ConnectionGeneration));

		int replacementIndex = scripted.Attempts.Count;
		Task<LanguageServerStartupResult> replacement = client.EnsureStartedAsync(CancellationToken.None);

		// The shutdown request shows that the client detached the old connection and began replacing it.
		await WaitForWrittenTextAsync(replacedServer.Recording, "\"method\":\"shutdown\"").ConfigureAwait(false);

		replacedServer.Responses.Push(buildResponse(requestId));

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionSupersededException>(async () => await requestTask.ConfigureAwait(false))
			.ConfigureAwait(false);

		await CompleteScriptedStartupAsync(
				startTask: replacement,
				attempts: scripted.Attempts,
				attemptIndex: replacementIndex,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task TryMarkConnectionUnhealthy_WithNonPositiveGeneration_ReturnsFalseAndKeepsReadiness()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		// Generation 0 marks the pre-start state, so there is nothing to invalidate for it or for negative values.
		Assert.IsFalse(client.TryMarkConnectionUnhealthy(0));
		Assert.IsFalse(client.TryMarkConnectionUnhealthy(-1));
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WithTypedSuccessfulResult_ReturnsTheDeserializedValue()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Task<TestValuePayload> requestTask = client.SendRequestAsync<TestValuePayload>("example/echo", new { }, CancellationToken.None);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "example/echo").ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "{\"value\":42}"));

		TestValuePayload result = await requestTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(42, result.Value);
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	private sealed class TestValuePayload
	{
		public int Value { get; init; }
	}

	[TestMethod]
	public async Task SendRequestAsync_WithNullParameters_WritesTheRequestWithoutAParamsMember()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		Task<TestValuePayload> requestTask = scripted.Client.SendRequestAsync<TestValuePayload>(
			"example/void",
			parameters: null,
			CancellationToken.None
		);

		int requestId = await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "example/void").ConfigureAwait(false);

		scripted.Server.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "{\"value\":7}"));

		Assert.AreEqual(7, (await requestTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false)).Value);

		string body = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(scripted.Server.Recording.GetWrittenText())
			.Single(message => message.Method == "example/void")
			.BodyJson;

		using var frame = JsonDocument.Parse(body);

		Assert.IsFalse(frame.RootElement.TryGetProperty("params", out _), body);
	}

	[TestMethod]
	public async Task Disposal_WritesTheShutdownRequestAndTheExitNotificationWithoutAParamsMember()
	{
		ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);
		RecordingStream recording = scripted.Server.Recording;

		await scripted.DisposeAsync().ConfigureAwait(false);

		List<(string? Method, string BodyJson)> messages = JsonRpcFrameTestHelpers.ExtractWrittenMessages(recording.GetWrittenText());

		foreach (string method in new[] { "shutdown", "exit" })
		{
			string body = messages.Single(message => message.Method == method).BodyJson;
			using var frame = JsonDocument.Parse(body);

			Assert.IsFalse(frame.RootElement.TryGetProperty("params", out _), body);
		}

		// The initialized notification is the one message of the handshake that the protocol gives an empty object.
		using var initialized = JsonDocument.Parse(messages.Single(message => message.Method == "initialized").BodyJson);

		Assert.AreEqual(JsonValueKind.Object, initialized.RootElement.GetProperty("params").ValueKind);
	}

	[TestMethod]
	public async Task SendMethods_WithBlankMethod_ThrowArgumentException()
	{
		using var client = new LanguageServerClient(
			workspaceRootFolderPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			hooks: null,
			options: s_defaultClientOptions
		);

		await Assert
			.ThrowsExactlyAsync<ArgumentException>(async () =>
				await client.SendNotificationAsync(" ", parameters: null, CancellationToken.None).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ArgumentException>(async () =>
				await client.SendRequestAsync<object>(" ", new object(), CancellationToken.None).ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SendRequestAsync_WhenCancellationIsRequestedForAnInFlightRequest_CancelsTheWaitAndKeepsTheSessionReady()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		using var cancellationSource = new CancellationTokenSource();

		Task<JsonElement> requestTask = client.SendRequestAsync<JsonElement>(
			"workspace/configuration",
			new WorkspaceConfigurationParams([]),
			cancellationSource.Token
		);

		// Wait for the request to be written before canceling, so the cancellation reaches the in-flight
		// JSON-RPC request rather than the pre-send fast path.
		await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "workspace/configuration").ConfigureAwait(false);
		cancellationSource.Cancel();

		// The caller's token must bound the wait even though this server never answers: the request has to
		// complete as canceled instead of waiting for a response that will not arrive. The bounded wait fails
		// red with a timeout instead of blocking forever when the token stops bounding the wait.
		bool canceled = false;

		try
		{
			await requestTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			canceled = true;
		}

		Assert.IsTrue(canceled, "The in-flight request must complete as canceled when the caller cancels it.");

		// The cancellation is still forwarded to the server so it can stop working on the request.
		await WaitForWrittenTextAsync(scripted.Server.Recording, "$/cancelRequest").ConfigureAwait(false);

		// A host-canceled request is not a connection failure, so the ready session must survive it.
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendRequestAsync_WithAnAlreadyCanceledToken_FailsCanceledWithoutInvalidatingTheConnection()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		using var cancellationSource = new CancellationTokenSource();
		cancellationSource.Cancel();

		bool canceled = false;

		try
		{
			await client
				.SendRequestAsync<JsonElement>("workspace/configuration", new WorkspaceConfigurationParams([]), cancellationSource.Token)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			canceled = true;
		}

		Assert.IsTrue(canceled, "Expected the request to be canceled before it was sent.");
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}
}
