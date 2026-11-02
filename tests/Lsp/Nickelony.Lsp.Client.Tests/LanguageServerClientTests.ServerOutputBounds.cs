using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private const int SmallFrameBytesMaximum = 4096;

	private static LanguageServerClientOptions FrameBoundedOptions(int? frameBytesMaximum) =>
		s_briefTeardownClientOptions with
		{
			ServerOutput = ServerOutputOptions.Default with { FrameBytesMaximum = frameBytesMaximum },
		};

	[TestMethod]
	public async Task ServerMessage_ForAFramePastTheBound_EndsTheSessionAndFailsTheRequestWithTheBoundNamed()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		using var serverFrameStream = new ScriptedServerFrameStream();
		using var hostOutputStream = new RecordingStream();

		await using var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			options: FrameBoundedOptions(SmallFrameBytesMaximum),
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		ConnectionSession session = CreateConnectionSession(
			client,
			generation: 1,
			process: null,
			serverOutputStream: serverFrameStream,
			serverInputStream: hostOutputStream,
			startListening: true
		);

		SetActiveSession(client, session);
		SetReadyState(client, true);

		var unavailable = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		client.ConnectionUnavailable += (_, _) => unavailable.TrySetResult(true);

		Task<JsonElement> request = client.SendRequestAsync<JsonElement>("test/request", new { }, CancellationToken.None);

		await WaitForRequestIdAsync(hostOutputStream).ConfigureAwait(false);

		serverFrameStream.Push(
			JsonRpcFrameTestHelpers.BuildNotification("$/hello", "{\"text\":\"" + new string('x', SmallFrameBytesMaximum) + "\"}")
		);

		await unavailable.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		LanguageServerConnectionUnavailableException failure = await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () => await request.ConfigureAwait(false))
			.ConfigureAwait(false);

		Assert.IsFalse(client.IsReady);
		Assert.Contains(nameof(ServerOutputOptions.FrameBytesMaximum), DescribeChain(failure), DescribeChain(failure));

		Assert.Contains(
			log => log.StartsWith("Error|", StringComparison.Ordinal) && log.Contains(nameof(ServerOutputOptions.FrameBytesMaximum), StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheInitializeAnswerPassesTheFrameBound_FailsWithTheBoundNamed()
	{
		var attempts = new List<ScriptedStartupAttempt>();

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts, FrameBoundedOptions(SmallFrameBytesMaximum));

		Task<LanguageServerStartupResult> start = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count > 0, TestPolling.DefaultTimeout, "Timed out waiting for the startup attempt to begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.SetPayload(
			JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "{\"capabilities\":{},\"padding\":\"" + new string('p', 2 * SmallFrameBytesMaximum) + "\"}")
		);

		LanguageServerStartupResult result = await start.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsInstanceOfType<ServerOutputLimitException>(result.Failure);
		Assert.Contains(nameof(ServerOutputOptions.FrameBytesMaximum), result.Failure.Message);
	}

	[TestMethod]
	public async Task ServerMessage_ForAFrameThatFitsTheBound_ReachesTheClient()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		using var serverFrameStream = new ScriptedServerFrameStream();
		using var hostOutputStream = new RecordingStream();

		string frame = JsonRpcFrameTestHelpers.BuildNotification("window/logMessage", "{\"type\":3,\"message\":\"frame-within-bound\"}");

		await using var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			options: FrameBoundedOptions(frameBytesMaximum: System.Text.Encoding.UTF8.GetByteCount(frame)),
			logger: logger.CreateLogger<LanguageServerClient>()
		);

		ConnectionSession session = CreateConnectionSession(
			client,
			generation: 1,
			process: null,
			serverOutputStream: serverFrameStream,
			serverInputStream: hostOutputStream,
			startListening: true
		);

		SetActiveSession(client, session);
		SetReadyState(client, true);

		serverFrameStream.Push(frame);

		await TestPolling
			.UntilAsync(
				() => logger.Logs.Any(log => log.Contains("frame-within-bound", StringComparison.Ordinal)),
				TestPolling.DefaultTimeout,
				"The frame at the bound should reach the client."
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.IsFalse(session.JsonRpc!.Completion.IsCompleted);
	}

	[TestMethod]
	public async Task ServerMessage_WithNoFrameBound_ReadsAFrameOfAnySize()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		using var serverFrameStream = new ScriptedServerFrameStream();
		using var hostOutputStream = new RecordingStream();

		await using var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			options: s_briefTeardownClientOptions with
			{
				ServerOutput = ServerOutputOptions.Default with { FrameBytesMaximum = null, LoggedTextCharactersMaximum = null },
			},

			logger: logger.CreateLogger<LanguageServerClient>()
		);

		ConnectionSession session = CreateConnectionSession(
			client,
			generation: 1,
			process: null,
			serverOutputStream: serverFrameStream,
			serverInputStream: hostOutputStream,
			startListening: true
		);

		SetActiveSession(client, session);
		SetReadyState(client, true);

		serverFrameStream.Push(
			JsonRpcFrameTestHelpers.BuildNotification(
				"window/logMessage",
				"{\"type\":3,\"message\":\"" + new string('y', 3 * SmallFrameBytesMaximum) + "\"}"
			)
		);

		await TestPolling
			.UntilAsync(
				() => logger.Logs.Any(log => log.Contains(new string('y', 3 * SmallFrameBytesMaximum), StringComparison.Ordinal)),
				TestPolling.DefaultTimeout,
				"A client with no bound should read and log the whole message."
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
	}

	private static string DescribeChain(Exception exception)
	{
		var messages = new List<string>();

		for (Exception? current = exception; current is not null; current = current.InnerException)
			messages.Add(current.GetType().Name + ": " + current.Message);

		return string.Join(Environment.NewLine, messages);
	}
}
