using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task Handshake_WithScriptedResponses_PublishesCapabilitiesAndPushesSettingsInOrder()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				options: new LanguageServerClientOptions
				{
					SettingsFactory = static () => CreateExampleSettings("4.0"),
					ShutdownRequestTimeout = s_briefShutdownRequestTimeout,
				},

				initializeResultJson: """
				{
				  "capabilities": {
				    "textDocumentSync": 2,
				    "referencesProvider": true,
				    "semanticTokensProvider": {
				      "full": { "delta": true },
				      "legend": {
				        "tokenTypes": [ "keyword" ],
				        "tokenModifiers": [ "declaration" ]
				      }
				    }
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		RecordingStream recordingStream = scripted.Server.Recording;

		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.Incremental, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsReferences);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsSemanticTokensFull);
		Assert.AreSequenceEqual(["keyword"], [.. client.NegotiatedCapabilities.SemanticTokenTypes]);
		Assert.AreSequenceEqual(["declaration"], [.. client.NegotiatedCapabilities.SemanticTokenModifiers]);

		await TestPolling
			.UntilAsync(
				() => recordingStream.GetWrittenText().Contains("workspace/didChangeConfiguration", StringComparison.Ordinal),
				TimeSpan.FromSeconds(5),
				"The handshake should push the settings notification after initialization completes."
			)
			.ConfigureAwait(false);

		string writtenText = recordingStream.GetWrittenText();
		List<(string? Method, string BodyJson)> writtenMessages = JsonRpcFrameTestHelpers.ExtractWrittenMessages(writtenText);

		Assert.AreSequenceEqual(
			["initialize", "initialized", "workspace/didChangeConfiguration"],
			[.. writtenMessages.Where(message => message.Method is not null).Select(message => message.Method!)]
		);

		(string? Method, string BodyJson) initializeMessage = writtenMessages.Single(message => message.Method == "initialize");
		using var initializeDocument = JsonDocument.Parse(initializeMessage.BodyJson);

		JsonElement initializeParameters = initializeDocument.RootElement.GetProperty("params");

		Assert.IsTrue(initializeParameters.TryGetProperty("processId", out JsonElement processIdElement));
		Assert.AreEqual(JsonValueKind.Number, processIdElement.ValueKind);
		Assert.AreEqual(Environment.ProcessId, processIdElement.GetInt32());
		Assert.AreEqual(FileUriConversion.FromPath(TestPaths.Root), initializeParameters.GetProperty("rootUri").GetString());
		Assert.AreEqual(JsonValueKind.Object, initializeParameters.GetProperty("capabilities").ValueKind);

		(string? Method, string BodyJson) configurationMessage = writtenMessages.Single(message =>
			message.Method == "workspace/didChangeConfiguration"
		);

		using var configurationDocument = JsonDocument.Parse(configurationMessage.BodyJson);
		JsonElement settings = configurationDocument.RootElement.GetProperty("params").GetProperty("settings");

		Assert.AreEqual("4.0", settings.GetProperty("example").GetProperty("runtime").GetProperty("version").GetString());
	}

	[TestMethod]
	public async Task Handshake_WithPascalCaseSettingsKeys_PushesTheKeysAsSpelled()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				options: new LanguageServerClientOptions
				{
					SettingsFactory = static () =>
						new JsonObject { ["Example"] = new JsonObject { ["Runtime"] = new JsonObject { ["Version"] = "4.0" } } },

					ShutdownRequestTimeout = s_briefShutdownRequestTimeout,
				},

				initializeResultJson: """
				{
				  "capabilities": { "textDocumentSync": 2 }
				}
				"""
			)
			.ConfigureAwait(false);

		RecordingStream recordingStream = scripted.Server.Recording;

		await TestPolling
			.UntilAsync(
				() => recordingStream.GetWrittenText().Contains("workspace/didChangeConfiguration", StringComparison.Ordinal),
				TimeSpan.FromSeconds(5),
				"The handshake should push the settings notification after initialization completes."
			)
			.ConfigureAwait(false);

		List<(string? Method, string BodyJson)> writtenMessages = JsonRpcFrameTestHelpers.ExtractWrittenMessages(recordingStream.GetWrittenText());

		(string? Method, string BodyJson) configurationMessage = writtenMessages.Single(message =>
			message.Method == "workspace/didChangeConfiguration"
		);

		using var configurationDocument = JsonDocument.Parse(configurationMessage.BodyJson);
		JsonElement settings = configurationDocument.RootElement.GetProperty("params").GetProperty("settings");

		// The client applies no naming policy to a JSON document, so a section such as LuaLS's "Lua" keeps its casing.
		Assert.AreEqual("4.0", settings.GetProperty("Example").GetProperty("Runtime").GetProperty("Version").GetString());
	}

	[TestMethod]
	public async Task Handshake_WhenInitializeResultIsNull_FailsWithTheMissingCapabilitiesDiagnostic()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(
			attempts,

			LanguageServerClientOptions.Default with
			{
				ShutdownRequestTimeout = s_briefShutdownRequestTimeout,
			}
		);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count > 0, TestPolling.DefaultTimeout, "Timed out waiting for the scripted startup attempt to begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, "null"));

		LanguageServerStartupResult result = await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsInstanceOfType<NotSupportedException>(result.Exception);
		Assert.IsNotNull(result.Exception);
		Assert.IsTrue(result.Exception.Message.Contains("server capabilities", StringComparison.OrdinalIgnoreCase));
	}
}
