using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	/// <summary>
	/// Drives the real JSON-RPC round trip for the server-to-client messages this client deliberately does not service, so the acknowledgment
	/// contract is pinned on the wire instead of only through log assertions.
	/// </summary>
	[TestMethod]
	public async Task ServerMessage_ForUnservicedRequestsAndNotifications_AnswersWithNullAndNeverFaults()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ScriptedServerFrameStream serverFrameStream = scripted.Server.Responses;
		RecordingStream hostOutputStream = scripted.Server.Recording;

		// A server request this client deliberately does not service must still be answered - with a null result,
		// not a method-not-found error - so the server's call never deadlocks. The unsupported notifications
		// must be swallowed without a reply frame.
		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildRequest(1, "window/workDoneProgress/create", """{"token":"task-1"}"""));
		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildNotification("telemetry/event", """{"event":"startup"}"""));
		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildNotification("$/progress", """{"token":"task-1"}"""));
		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildNotification("$/hello", """{"text":"hello"}"""));

		await TestPolling
			.UntilAsync(
				() => JsonRpcFrameTestHelpers.ExtractWrittenMessages(hostOutputStream.GetWrittenText()).Any(message => message.Method is null),
				TimeSpan.FromSeconds(5),
				"The client should answer the unserviced server request."
			)
			.ConfigureAwait(false);

		// Give an erroneous extra reply frame the chance to be written before asserting exactly one response.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		var responses = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(hostOutputStream.GetWrittenText())
			.Where(message => message.Method is null)
			.ToList();

		Assert.HasCount(1, responses, hostOutputStream.GetWrittenText());

		using var responseDocument = JsonDocument.Parse(responses[0].BodyJson);

		JsonElement response = responseDocument.RootElement;

		Assert.AreEqual(1, response.GetProperty("id").GetInt32());
		Assert.IsFalse(response.TryGetProperty("error", out _));
		Assert.AreEqual(JsonValueKind.Null, response.GetProperty("result").ValueKind);
		Assert.IsFalse(scripted.Session.JsonRpc!.Completion.IsFaulted);

		// The acknowledgment is logged as an ignored server message rather than surfaced to the host.
		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("window/workDoneProgress/create", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task ServerMessage_RequestWithNullParams_ReachesItsRpcMethodAndIsAnswered()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ScriptedServerFrameStream serverFrameStream = scripted.Server.Responses;
		RecordingStream hostOutputStream = scripted.Server.Recording;

		var refreshRequested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		client.SemanticTokensRefreshRequested += (_, _) => refreshRequested.TrySetResult(true);

		// LuaLS sends its parameterless refresh requests with "params": null, which JSON-RPC allows to mean no parameters.
		serverFrameStream.Push(JsonRpcFrameTestHelpers.BuildRequest(5, "workspace/semanticTokens/refresh", "null"));

		await refreshRequested.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		await TestPolling
			.UntilAsync(
				() => JsonRpcFrameTestHelpers.ExtractWrittenMessages(hostOutputStream.GetWrittenText()).Any(message => message.Method is null),
				TimeSpan.FromSeconds(5),
				"The client should answer the refresh request."
			)
			.ConfigureAwait(false);

		(string? _, string bodyJson) = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(hostOutputStream.GetWrittenText())
			.Single(message => message.Method is null);

		using var responseDocument = JsonDocument.Parse(bodyJson);

		Assert.AreEqual(5, responseDocument.RootElement.GetProperty("id").GetInt32());
		Assert.IsFalse(responseDocument.RootElement.TryGetProperty("error", out _), bodyJson);

		Assert.DoesNotContain(
			log => log.Contains("malformed language server frame", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}
}
