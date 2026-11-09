using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private const int SmallMaxFrameBytes = 4096;

	private static LanguageServerClientOptions FrameBoundedOptions(int? maxFrameBytes)
	{
		return s_briefTeardownClientOptions with { ServerOutput = LanguageServerOutputOptions.Default with { MaxFrameBytes = maxFrameBytes } };
	}

	[TestMethod]
	public async Task ServerMessage_ForAFramePastTheBound_EndsTheSessionAndFailsTheRequestWithTheBoundNamed()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(FrameBoundedOptions(SmallMaxFrameBytes), logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ScriptedServerFrameStream serverFrameStream = scripted.Server.Responses;

		var unavailable = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		client.ConnectionUnavailable += (_, _) => unavailable.TrySetResult(true);

		Task<JsonElement> request = client.SendRequestAsync<JsonElement>("test/request", new { }, CancellationToken.None);

		await AwaitWrittenRequestIdAsync(scripted.Server.Recording, "test/request").ConfigureAwait(false);

		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildNotification("$/hello", "{\"text\":\"" + new string('x', SmallMaxFrameBytes) + "\"}"));

		await unavailable.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		LanguageServerConnectionUnavailableException failure = await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () => await request.ConfigureAwait(false))
			.ConfigureAwait(false);

		Assert.IsFalse(client.IsReady);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), DescribeChain(failure), DescribeChain(failure));

		Assert.Contains(
			log =>
				log.StartsWith("Error|", StringComparison.Ordinal)
				&& log.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WhenTheInitializeAnswerPassesTheFrameBound_FailsWithTheBoundNamed()
	{
		var attempts = new List<ScriptedStartupAttempt>();

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts, FrameBoundedOptions(SmallMaxFrameBytes));

		Task<LanguageServerStartupResult> start = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count > 0, TestPolling.DefaultTimeout, "Timed out waiting for the startup attempt to begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(
			JsonRpcFrameTestHelpers.BuildResultResponse(
				requestId,
				"{\"capabilities\":{},\"padding\":\"" + new string('p', 2 * SmallMaxFrameBytes) + "\"}"
			)
		);

		LanguageServerStartupResult result = await start.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsInstanceOfType<ServerOutputLimitException>(result.Exception);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxFrameBytes), result.Exception.Message);
	}

	[TestMethod]
	public async Task ServerMessage_ForAFrameThatFitsTheBound_ReachesTheClient()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		string frame = JsonRpcFrameTestHelpers.BuildNotification("window/logMessage", "{\"type\":3,\"message\":\"frame-within-bound\"}");

		// The bound is the size of the notification, so the answer to the initialize request has to stay under it.
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				FrameBoundedOptions(maxFrameBytes: System.Text.Encoding.UTF8.GetByteCount(frame)),
				initializeResultJson: """{"capabilities":{"textDocumentSync":2}}""",
				logger: logger.CreateLogger<LanguageServerClient>()
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		scripted.Server.Responses.Push(frame);

		await TestPolling
			.UntilAsync(
				() => logger.Logs.Any(log => log.Contains("frame-within-bound", StringComparison.Ordinal)),
				TestPolling.DefaultTimeout,
				"The frame at the bound should reach the client."
			)
			.ConfigureAwait(false);

		Assert.IsTrue(client.IsReady);
		Assert.IsFalse(scripted.Session.JsonRpc!.Completion.IsCompleted);
	}

	[TestMethod]
	public async Task ServerMessage_WithNoFrameBound_ReadsAFrameOfAnySize()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				s_briefTeardownClientOptions with
				{
					ServerOutput = LanguageServerOutputOptions.Default with { MaxFrameBytes = null, MaxLoggedTextCharacters = null },
				},

				logger: logger.CreateLogger<LanguageServerClient>()
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		scripted.Server.Responses.Push(
			JsonRpcFrameTestHelpers.BuildNotification(
				"window/logMessage",
				"{\"type\":3,\"message\":\"" + new string('y', 3 * SmallMaxFrameBytes) + "\"}"
			)
		);

		await TestPolling
			.UntilAsync(
				() => logger.Logs.Any(log => log.Contains(new string('y', 3 * SmallMaxFrameBytes), StringComparison.Ordinal)),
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
