using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private const string DidChangeConfigurationMethod = "workspace/didChangeConfiguration";

	[TestMethod]
	public async Task PushSettingsAsync_WhenTheConnectionIsReady_SendsTheCurrentSettingsAndRefreshesTheSnapshot()
	{
		string version = "1.0";

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(options: new LanguageServerClientOptions { SettingsFactory = () => CreateExampleSettings(version) })
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		RecordingStream recordingStream = scripted.Server.Recording;

		ClientRpcTarget rpcTarget = CreateRpcTarget(client, scripted.Generation);

		await client.PushSettingsAsync(CancellationToken.None).ConfigureAwait(false);

		version = "2.0";

		// A host change alone does not reach the answers; only a push reads the host's settings again.
		Assert.AreEqual("1.0", ReadExampleRuntimeVersion(rpcTarget));

		await client.PushSettingsAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual("2.0", ReadExampleRuntimeVersion(rpcTarget));

		// The handshake pushed the settings first, then each explicit push wrote the settings it read.
		List<(string? Method, string BodyJson)> pushes = await WaitForWrittenMessagesAsync(recordingStream, DidChangeConfigurationMethod, count: 3)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual(["1.0", "1.0", "2.0"], [.. pushes.Select(static push => ReadPushedRuntimeVersion(push.BodyJson))]);
	}

	[TestMethod]
	public async Task PushSettingsAsync_WhenTheSettingsFactoryThrows_LogsAWarningAndSendsNothing()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		// The handshake reads the settings once, so the factory fails only after the client is ready.
		bool factoryFails = false;

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				logger: logger.CreateLogger<LanguageServerClient>(),

				options: new LanguageServerClientOptions
				{
					SettingsFactory = () => factoryFails ? throw new InvalidOperationException("settings failure") : new JsonObject(),
				}
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		RecordingStream recordingStream = scripted.Server.Recording;

		factoryFails = true;

		// The handshake's own push is written asynchronously, so the call is judged by what it adds to that push.
		await WaitForWrittenMessagesAsync(recordingStream, DidChangeConfigurationMethod, count: 1).ConfigureAwait(false);

		int pushesBeforeTheCall = CountSentMethods(recordingStream.GetWrittenText(), DidChangeConfigurationMethod);

		await client.PushSettingsAsync(CancellationToken.None).ConfigureAwait(false);

		// The connection writes in send order, so once the sentinel is written a push that had been sent would be written too.
		await client.SendNotificationAsync("test/sentinel", parameters: null, CancellationToken.None).ConfigureAwait(false);
		await WaitForWrittenMessagesAsync(recordingStream, "test/sentinel", count: 1).ConfigureAwait(false);

		Assert.AreEqual(pushesBeforeTheCall, CountSentMethods(recordingStream.GetWrittenText(), DidChangeConfigurationMethod));

		Assert.IsTrue(client.IsReady);

		Assert.Contains(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("settings factory failed", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task PushSettingsAsync_WhenClientIsNotReady_ThrowsConnectionUnavailableWithoutRunningTheSettingsFactory()
	{
		int settingsFactoryCallCount = 0;

		await using ScriptedClient scripted = await ScriptedClient
			.StartParkedAsync(
				new LanguageServerClientOptions
				{
					SettingsFactory = () =>
					{
						Interlocked.Increment(ref settingsFactoryCallCount);
						return new JsonObject();
					},
				}
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Assert.IsFalse(client.IsReady);

		await Assert
			.ThrowsExactlyAsync<LanguageServerConnectionUnavailableException>(async () =>
				await client.PushSettingsAsync(CancellationToken.None).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		Assert.AreEqual(0, settingsFactoryCallCount);
	}

	[TestMethod]
	public async Task PushSettingsAsync_AfterDisposal_ThrowsObjectDisposedException()
	{
		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			hooks: null,
			options: s_defaultClientOptions
		);

		client.Dispose();

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(async () => await client.PushSettingsAsync(CancellationToken.None).ConfigureAwait(false))
			.ConfigureAwait(false);
	}

	private static string? ReadExampleRuntimeVersion(ClientRpcTarget rpcTarget)
	{
		JsonElement?[] response = rpcTarget.WorkspaceConfiguration(
			new WorkspaceConfigurationParams([new WorkspaceConfigurationItemPayload("example.runtime")])
		);

		return JsonSerializer.SerializeToElement(response[0]).GetProperty("version").GetString();
	}

	private static string? ReadPushedRuntimeVersion(string messageBodyJson)
	{
		using var document = JsonDocument.Parse(messageBodyJson);

		return document
			.RootElement.GetProperty("params")
			.GetProperty("settings")
			.GetProperty("example")
			.GetProperty("runtime")
			.GetProperty("version")
			.GetString();
	}

	/// <summary>
	/// Waits until the connection has written at least <paramref name="count"/> messages of one method
	/// and returns them.
	/// </summary>
	private static async Task<List<(string? Method, string BodyJson)>> WaitForWrittenMessagesAsync(
		RecordingStream recordingStream,
		string method,
		int count
	)
	{
		List<(string? Method, string BodyJson)> messages = [];

		await TestPolling
			.UntilAsync(
				() =>
				{
					messages =
					[
						.. JsonRpcFrameTestHelpers
							.ExtractWrittenMessages(recordingStream.GetWrittenText())
							.Where(message => message.Method == method),
					];

					return messages.Count >= count;
				},

				TestPolling.DefaultTimeout,
				$"The connection should have written {count} '{method}' message(s)."
			)
			.ConfigureAwait(false);

		return messages;
	}
}
