using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	// The settings document of the form { "example": { "runtime": { "version": ... } } }; the client sends a JSON document's member names as spelled.
	private static JsonObject CreateExampleSettings(string version) =>
		new() { ["example"] = new JsonObject { ["runtime"] = new JsonObject { ["version"] = version } } };

	[TestMethod]
	public async Task SendNotificationAsync_WhenDidChangeConfigurationIsAlreadyCanceled_PreservesCachedSettingsSnapshot()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(options: new LanguageServerClientOptions { SettingsFactory = static () => CreateExampleSettings("4.0") })
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		using var cancellationSource = new CancellationTokenSource();

		cancellationSource.Cancel();

		ClientRpcTarget rpcTarget = CreateRpcTarget(client, scripted.Generation);

		JsonElement?[] initialResponse = rpcTarget.WorkspaceConfiguration(
			new WorkspaceConfigurationParams([new WorkspaceConfigurationItemPayload("Example.runtime")])
		);

		Assert.AreEqual("4.0", JsonSerializer.SerializeToElement(initialResponse[0]).GetProperty("version").GetString());

		await Assert
			.ThrowsExactlyAsync<OperationCanceledException>(async () =>
				await client
					.SendNotificationAsync(
						"workspace/didChangeConfiguration",
						new DidChangeConfigurationParams(new { Example = new { Runtime = new { Version = "4.1" } } }),
						cancellationSource.Token
					)
					.ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		JsonElement?[] responseAfterFailure = rpcTarget.WorkspaceConfiguration(
			new WorkspaceConfigurationParams([new WorkspaceConfigurationItemPayload("Example.runtime")])
		);

		Assert.AreEqual("4.0", JsonSerializer.SerializeToElement(responseAfterFailure[0]).GetProperty("version").GetString());
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(scripted.Generation, client.ConnectionGeneration);
	}

	[TestMethod]
	public async Task SendNotificationAsync_WhenDidChangeConfigurationPayloadHasNoSettings_WritesTheHostObjectInLowerCamelCase()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(options: new LanguageServerClientOptions { SettingsFactory = static () => CreateExampleSettings("4.0") })
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		RecordingStream recordingStream = scripted.Server.Recording;

		// A payload that is neither a DidChangeConfigurationParams nor carries a settings member cannot be
		// normalized, so the fallback must forward the host's object instead of wrapping or dropping it. The message options write
		// its members in lower camel case.
		await client
			.SendNotificationAsync("workspace/didChangeConfiguration", new { UnrelatedMember = "value" }, CancellationToken.None)
			.ConfigureAwait(false);

		// StreamJsonRpc completes the notification task once local dispatch is handed off, before the connection has
		// necessarily flushed the bytes, so the write is polled for instead of read synchronously. The handshake wrote its own
		// configuration push, so the poll waits for the member that only the fallback carries.
		await WaitForWrittenTextAsync(recordingStream, "unrelatedMember").ConfigureAwait(false);

		List<(string? Method, string BodyJson)> messages = JsonRpcFrameTestHelpers.ExtractWrittenMessages(recordingStream.GetWrittenText());

		(string? Method, string BodyJson) message = messages.Single(message =>
			message.Method == "workspace/didChangeConfiguration" && message.BodyJson.Contains("unrelatedMember", StringComparison.Ordinal)
		);

		using var document = JsonDocument.Parse(message.BodyJson);

		JsonElement parameters = document.RootElement.GetProperty("params");

		Assert.IsTrue(parameters.TryGetProperty("unrelatedMember", out JsonElement value));
		Assert.AreEqual("value", value.GetString());
		Assert.IsFalse(parameters.TryGetProperty("UnrelatedMember", out _));
		Assert.IsFalse(parameters.TryGetProperty("settings", out _));
	}

	[TestMethod]
	public async Task SendNotificationAsync_WithTypedPascalCaseSettings_PushesAndServesTheSameCasing()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		RecordingStream serverInputStream = scripted.Server.Recording;

		ClientRpcTarget rpcTarget = CreateRpcTarget(client, scripted.Generation);

		await client
			.SendNotificationAsync(
				"workspace/didChangeConfiguration",
				new DidChangeConfigurationParams(new PascalCaseSettings { Example = new PascalCaseSettingsSection { MaxPreload = 4 } }),
				CancellationToken.None
			)
			.ConfigureAwait(false);

		// The pushed notification and the workspace/configuration answers must use the same member casing.
		string writtenText = await WaitForWrittenTextAsync(serverInputStream, "\"maxPreload\":4").ConfigureAwait(false);

		Assert.IsFalse(writtenText.Contains("\"MaxPreload\"", StringComparison.Ordinal), writtenText);

		JsonElement?[] response = rpcTarget.WorkspaceConfiguration(
			new WorkspaceConfigurationParams([
				new WorkspaceConfigurationItemPayload("example"),
				new WorkspaceConfigurationItemPayload("example.maxPreload"),
			])
		);

		Assert.HasCount(2, response);
		Assert.AreEqual(4, JsonSerializer.SerializeToElement(response[1]).GetInt32());
		Assert.AreEqual(4, JsonSerializer.SerializeToElement(response[0]).GetProperty("maxPreload").GetInt32());
	}

	private sealed class PascalCaseSettings
	{
		public PascalCaseSettingsSection? Example { get; init; }
	}

	private sealed class PascalCaseSettingsSection
	{
		public int MaxPreload { get; init; }
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task WorkspaceFolders_ReturnsDriveRootPathWhenWorkspaceRootIsDriveRoot()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [@"C:\"]).ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		WorkspaceFolder[] workspaceFolders = rpcTarget.WorkspaceFolders()!;

		Assert.HasCount(1, workspaceFolders);
		Assert.AreEqual(FileUriConversion.FromPath(@"C:\"), workspaceFolders[0].Uri);

		// A drive root has no file name; the folder name is the root path itself, not the misleading "C:".
		Assert.AreEqual(@"C:\", workspaceFolders[0].Name);
	}

	[TestMethod]
	public async Task WorkspaceConfiguration_StaleConnectionGeneration_ReturnsNullValues()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(options: new LanguageServerClientOptions { SettingsFactory = static () => CreateExampleSettings("5.4") })
			.ConfigureAwait(false);

		long staleGeneration = scripted.Generation;

		await scripted.RestartAsync().ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, staleGeneration);

		JsonElement?[] response = rpcTarget.WorkspaceConfiguration(
			new WorkspaceConfigurationParams([
				new WorkspaceConfigurationItemPayload("Example"),
				new WorkspaceConfigurationItemPayload("Example.runtime"),
			])
		);

		Assert.HasCount(2, response);
		Assert.IsNull(response[0]);
		Assert.IsNull(response[1]);
	}

	[TestMethod]
	public async Task WorkspaceFolders_StaleConnectionGeneration_ReturnsEmptyArray()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		long staleGeneration = scripted.Generation;

		await scripted.RestartAsync().ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, staleGeneration);
		WorkspaceFolder[] workspaceFolders = rpcTarget.WorkspaceFolders()!;

		Assert.IsEmpty(workspaceFolders);
	}

	[TestMethod]
	public async Task WorkspaceFolders_MultipleRoots_ReturnsEveryAdvertisedFolder()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(workspaceRootFolderPaths: [TestPaths.Root, TestPaths.SecondaryRoot])
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		WorkspaceFolder[] workspaceFolders = rpcTarget.WorkspaceFolders()!;

		Assert.HasCount(2, workspaceFolders);
		Assert.AreEqual(FileUriConversion.FromPath(LocalPath.Normalize(TestPaths.Root)), workspaceFolders[0].Uri);
		Assert.AreEqual("Workspace", workspaceFolders[0].Name);
		Assert.AreEqual(FileUriConversion.FromPath(LocalPath.Normalize(TestPaths.SecondaryRoot)), workspaceFolders[1].Uri);
		Assert.AreEqual("Secondary", workspaceFolders[1].Name);
	}

	[TestMethod]
	public void Constructor_WithNullWorkspaceRoots_ThrowsArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new LanguageServerClient(workspaceRootFolderPaths: null!, transport: s_exampleTransport, hooks: null, options: s_defaultClientOptions)
		);
	}

	[TestMethod]
	public void Constructor_WithWhitespaceWorkspaceRootEntry_ThrowsArgumentException()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClient(workspaceRootFolderPaths: ["   "], transport: s_exampleTransport, hooks: null, options: s_defaultClientOptions)
		);
	}

	[TestMethod]
	public void Constructor_WithARelativeWorkspaceRootEntry_NamesTheConstructorParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClient(
				workspaceRootFolderPaths: ["relative/root"],
				transport: s_exampleTransport,
				hooks: null,
				options: s_defaultClientOptions
			)
		);

		Assert.AreEqual("workspaceRootFolderPaths", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_WithNormalizedDuplicateWorkspaceRoots_ThrowsArgumentException()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new LanguageServerClient(
				workspaceRootFolderPaths: [TestPaths.Root, TestPaths.WithAlternateSeparators(TestPaths.Root)],
				transport: s_exampleTransport,
				hooks: null,
				options: s_defaultClientOptions
			)
		);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithTheDefaultSettingsFactory_PushesAnEmptyConfigurationPayload()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(attempts);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		ScriptedStartupAttempt attempt = await CompleteScriptedStartupAsync(
				startTask,
				attempts,
				attemptIndex: 0,
				initializeResultJson: ReadyCapabilitiesJson
			)
			.ConfigureAwait(false);

		// The configuration push is written after the handshake completes, so the recording is waited on rather
		// than sampled: the settings body is the later part of that write, so waiting for it also proves the
		// notification frame was written. Asserting immediately raced the writer under load.
		string writtenText = await WaitForWrittenTextAsync(attempt.Recording, "\"settings\":{}").ConfigureAwait(false);

		// A host that never configures settings must still push a valid (empty) configuration so the server does
		// not have to guess whether the client supports the notification.
		Assert.IsTrue(writtenText.Contains("\"method\":\"workspace/didChangeConfiguration\"", StringComparison.Ordinal), writtenText);
		Assert.IsTrue(writtenText.Contains("\"settings\":{}", StringComparison.Ordinal), writtenText);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_WithASettingsFactoryThatReturnsNull_FailsStartupWithArgumentNullException()
	{
		List<ScriptedStartupAttempt> attempts = [];

		await using LanguageServerClient client = CreateScriptedStartupClient(
			attempts,
			new LanguageServerClientOptions { SettingsFactory = static () => null! }
		);

		Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => attempts.Count > 0, TestPolling.DefaultTimeout, "Timed out waiting for the scripted startup attempt to begin.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = attempts[0];
		int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, ReadyCapabilitiesJson));

		// The settings push is part of the handshake, so a provider that violates its non-null contract must fail
		// the startup attempt with the contract exception instead of publishing readiness with a null payload.
		LanguageServerStartupResult result = await startTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(result.Succeeded);
		Assert.IsInstanceOfType<ArgumentNullException>(result.Exception);
		Assert.IsFalse(client.IsReady);
	}

	[TestMethod]
	public async Task EnsureStartedAsync_OnARestart_AnswersAConfigurationRequestWithTheSettingsOfTheRestart()
	{
		string version = "old";
		bool holdSessionStart = false;

		var releaseSessionStart = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		LanguageServerClientOptions options = s_defaultClientOptions with
		{
			SettingsFactory = () => CreateExampleSettings(version),

			SessionStartNotificationsFactory = (_, cancellationToken) =>
			{
				if (holdSessionStart)
					releaseSessionStart.Task.Wait(cancellationToken);

				return [];
			},
		};

		await using ScriptedClient scripted = await ScriptedClient.StartAsync(options).ConfigureAwait(false);

		await scripted.Client.StopAsync(CancellationToken.None).ConfigureAwait(false);

		// The host changes a setting while the server is down, and the server that starts next reads it.
		version = "new";
		holdSessionStart = true;

		Task<LanguageServerStartupResult> start = scripted.Client.EnsureStartedAsync(CancellationToken.None);

		await TestPolling
			.UntilAsync(() => scripted.Attempts.Count > 1, TestPolling.DefaultTimeout, "The restart should open a second connection.")
			.ConfigureAwait(false);

		ScriptedStartupAttempt attempt = scripted.Attempts[1];
		int initializeId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(initializeId, ReadyCapabilitiesJson));
		await WaitForWrittenTextAsync(attempt.Recording, "\"method\":\"initialized\"").ConfigureAwait(false);

		// A server pulls its configuration as soon as it reads the initialized notification, before the session-start notifications go out.
		attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildRequest(900, "workspace/configuration", """{"items":[{"section":"example.runtime"}]}"""));

		string written = await WaitForWrittenTextAsync(attempt.Recording, "\"id\":900").ConfigureAwait(false);

		releaseSessionStart.TrySetResult();
		Assert.IsTrue((await start.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false)).Succeeded);

		JsonElement answer = ReadResponse(written, id: 900).GetProperty("result")[0];

		Assert.AreEqual("new", answer.GetProperty("version").GetString());
	}
}
