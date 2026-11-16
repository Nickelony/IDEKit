using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task ServerTrace_WithTheLevelOfTheOptions_SendsItInTheInitializeRequest()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(options: LanguageServerClientOptions.Default with { Trace = TraceValue.Messages })
			.ConfigureAwait(false);

		JsonElement initializeParameters = ReadWrittenParameters(scripted.Server.Recording, "initialize");

		Assert.AreEqual("messages", initializeParameters.GetProperty("trace").GetString());
	}

	[TestMethod]
	public async Task ServerTrace_WithTheDefaultLevel_SendsNoTraceMember()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		JsonElement initializeParameters = ReadWrittenParameters(scripted.Server.Recording, "initialize");

		Assert.IsFalse(initializeParameters.TryGetProperty("trace", out _));
	}

	[TestMethod]
	public async Task SetTraceAsync_WhenTheConnectionIsReady_SendsTheLevelToTheServer()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		await scripted.Client.SetTraceAsync(TraceValue.Verbose, CancellationToken.None).ConfigureAwait(false);

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("$/setTrace", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the $/setTrace notification."
			)
			.ConfigureAwait(false);

		Assert.AreEqual("verbose", ReadWrittenParameters(scripted.Server.Recording, "$/setTrace").GetProperty("value").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_StartsTheNextSessionWithTheLevelItSet()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		await scripted.Client.SetTraceAsync(TraceValue.Verbose, CancellationToken.None).ConfigureAwait(false);
		await scripted.RestartAsync().ConfigureAwait(false);

		JsonElement initializeParameters = ReadWrittenParameters(scripted.Server.Recording, "initialize");

		Assert.AreEqual("verbose", initializeParameters.GetProperty("trace").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_WhenTheConnectionIsNotReady_KeepsTheLevelForTheNextSessionAndSendsNothing()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		Assert.IsTrue(scripted.Client.TryMarkConnectionUnhealthy(scripted.Generation));

		await scripted.Client.SetTraceAsync(TraceValue.Messages, CancellationToken.None).ConfigureAwait(false);

		Assert.DoesNotContain("$/setTrace", scripted.Server.Recording.GetWrittenText());

		await scripted.RestartAsync().ConfigureAwait(false);

		Assert.AreEqual("messages", ReadWrittenParameters(scripted.Server.Recording, "initialize").GetProperty("trace").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_WhileTheSessionStarts_SendsTheLevelOnceTheHandshakeIsDone()
	{
		LanguageServerClient? client = null;

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			InitializeParametersFactory = (_, parameters) =>
			{
				// The request took its trace member already, and the session is not ready yet, so the call keeps the level and sends nothing.
				client!.SetTraceAsync(TraceValue.Verbose, CancellationToken.None).GetAwaiter().GetResult();
				return parameters;
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync(options).ConfigureAwait(false);
		client = scripted.Client;

		await scripted.CompleteStartAsync().ConfigureAwait(false);

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("$/setTrace", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the $/setTrace notification once the session is ready."
			)
			.ConfigureAwait(false);

		Assert.IsFalse(ReadWrittenParameters(scripted.Server.Recording, "initialize").TryGetProperty("trace", out _));
		Assert.AreEqual("verbose", ReadWrittenParameters(scripted.Server.Recording, "$/setTrace").GetProperty("value").GetString());
	}

	[TestMethod]
	public async Task SetTraceAsync_AfterDisposal_ThrowsObjectDisposedException()
	{
		var client = new LanguageServerClient(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			transport: s_exampleTransport,
			hooks: null,
			options: s_defaultClientOptions
		);

		client.Dispose();

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(async () =>
				await client.SetTraceAsync(TraceValue.Off, CancellationToken.None).ConfigureAwait(false)
			)
			.ConfigureAwait(false);
	}

	private static JsonElement ReadWrittenParameters(RecordingStream recordingStream, string method)
	{
		(string? _, string bodyJson) = JsonRpcFrameTestHelpers
			.ExtractWrittenMessages(recordingStream.GetWrittenText())
			.First(message => message.Method == method);

		using var document = JsonDocument.Parse(bodyJson);

		return document.RootElement.GetProperty("params").Clone();
	}
}
