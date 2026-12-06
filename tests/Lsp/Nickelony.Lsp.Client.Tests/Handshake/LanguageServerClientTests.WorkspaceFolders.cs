using System.Text.Json;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	private const string FolderChangesCapabilitiesJson =
		"""{ "capabilities": { "textDocumentSync": 2, "workspace": { "workspaceFolders": { "supported": true, "changeNotifications": true } } } }""";

	private static string FolderPath(string name) => Path.Combine(TestPaths.Root, name);

	private static string[] WorkspaceFolderUris(JsonElement folders) =>
		[.. folders.EnumerateArray().Select(folder => folder.GetProperty("uri").GetString()!)];

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_WhenTheServerAskedForChanges_SendsTheFolderAndPublishesANewSnapshot()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root])
			.ConfigureAwait(false);

		WorkspaceFoldersSnapshot before = scripted.Client.WorkspaceFolders;
		WorkspaceFoldersChangedEventArgs? raised = null;

		scripted.Client.WorkspaceFoldersChanged += (_, change) => raised = change;

		Assert.IsTrue(await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false));

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("workspace/didChangeWorkspaceFolders", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the workspace/didChangeWorkspaceFolders notification."
			)
			.ConfigureAwait(false);

		JsonElement change = ReadWrittenParameters(scripted.Server.Recording, "workspace/didChangeWorkspaceFolders").GetProperty("event");

		Assert.AreSequenceEqual([FileUriConversion.FromPath(FolderPath("second"))], WorkspaceFolderUris(change.GetProperty("added")));
		Assert.AreEqual("second", change.GetProperty("added")[0].GetProperty("name").GetString());
		Assert.AreEqual(0, change.GetProperty("removed").GetArrayLength());

		Assert.AreEqual(before.Version + 1, scripted.Client.WorkspaceFolders.Version);
		Assert.AreSequenceEqual([TestPaths.Root, FolderPath("second")], [.. scripted.Client.WorkspaceFolders.RootFolderPaths]);
		Assert.AreEqual(1, before.RootFolderPaths.Count);
		Assert.IsNotNull(raised);
		Assert.AreSequenceEqual([FolderPath("second")], [.. raised.AddedRootFolderPaths]);
		Assert.AreEqual(before.Version, raised.Previous.Version);
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_WhenAHandlerCancelsTheTokenAfterTheChange_StillTellsTheServerAndReturnsTrue()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root])
			.ConfigureAwait(false);

		using var cancellation = new CancellationTokenSource();

		scripted.Client.WorkspaceFoldersChanged += (_, _) => cancellation.Cancel();

		Assert.IsTrue(await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), cancellation.Token).ConfigureAwait(false));
		Assert.IsTrue(cancellation.IsCancellationRequested);

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("workspace/didChangeWorkspaceFolders", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the workspace/didChangeWorkspaceFolders notification after the token was canceled."
			)
			.ConfigureAwait(false);

		JsonElement change = ReadWrittenParameters(scripted.Server.Recording, "workspace/didChangeWorkspaceFolders").GetProperty("event");

		Assert.AreSequenceEqual([FileUriConversion.FromPath(FolderPath("second"))], WorkspaceFolderUris(change.GetProperty("added")));
		Assert.AreSequenceEqual([TestPaths.Root, FolderPath("second")], [.. scripted.Client.WorkspaceFolders.RootFolderPaths]);
	}

	[TestMethod]
	public async Task RemoveWorkspaceFolderAsync_WhenAHandlerCancelsTheTokenAfterTheChange_StillTellsTheServerAndReturnsTrue()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root, FolderPath("second")])
			.ConfigureAwait(false);

		using var cancellation = new CancellationTokenSource();

		scripted.Client.WorkspaceFoldersChanged += (_, _) => cancellation.Cancel();

		Assert.IsTrue(await scripted.Client.RemoveWorkspaceFolderAsync(FolderPath("second"), cancellation.Token).ConfigureAwait(false));

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("workspace/didChangeWorkspaceFolders", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the workspace/didChangeWorkspaceFolders notification after the token was canceled."
			)
			.ConfigureAwait(false);

		JsonElement change = ReadWrittenParameters(scripted.Server.Recording, "workspace/didChangeWorkspaceFolders").GetProperty("event");

		Assert.AreSequenceEqual([FileUriConversion.FromPath(FolderPath("second"))], WorkspaceFolderUris(change.GetProperty("removed")));
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_WithATokenCanceledBeforeTheCall_ChangesNothingAndThrows()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root])
			.ConfigureAwait(false);

		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync().ConfigureAwait(false);

		await Assert
			.ThrowsAsync<OperationCanceledException>(() => scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), cancellation.Token))
			.ConfigureAwait(false);

		Assert.AreSequenceEqual([TestPaths.Root], [.. scripted.Client.WorkspaceFolders.RootFolderPaths]);
		Assert.DoesNotContain("workspace/didChangeWorkspaceFolders", scripted.Server.Recording.GetWrittenText());
	}

	[TestMethod]
	public async Task RemoveWorkspaceFolderAsync_WhenTheServerAskedForChanges_SendsTheRemovedFolder()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root, FolderPath("second")])
			.ConfigureAwait(false);

		Assert.IsTrue(await scripted.Client.RemoveWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false));

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("workspace/didChangeWorkspaceFolders", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the workspace/didChangeWorkspaceFolders notification."
			)
			.ConfigureAwait(false);

		JsonElement change = ReadWrittenParameters(scripted.Server.Recording, "workspace/didChangeWorkspaceFolders").GetProperty("event");

		Assert.AreEqual(0, change.GetProperty("added").GetArrayLength());
		Assert.AreSequenceEqual([FileUriConversion.FromPath(FolderPath("second"))], WorkspaceFolderUris(change.GetProperty("removed")));
		Assert.AreSequenceEqual([TestPaths.Root], [.. scripted.Client.WorkspaceFolders.RootFolderPaths]);
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_WhenTheServerDidNotAskForChanges_ChangesTheFoldersAndSendsNothing()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [TestPaths.Root]).ConfigureAwait(false);

		Assert.IsTrue(await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false));

		Assert.DoesNotContain("didChangeWorkspaceFolders", scripted.Server.Recording.GetWrittenText());
		Assert.AreSequenceEqual([TestPaths.Root, FolderPath("second")], [.. scripted.Client.WorkspaceFolders.RootFolderPaths]);
	}

	[TestMethod]
	public async Task WorkspaceFolderChanges_ForAFolderAlreadyHeldOrNotHeld_ChangeNothing()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root])
			.ConfigureAwait(false);

		int raised = 0;
		scripted.Client.WorkspaceFoldersChanged += (_, _) => Interlocked.Increment(ref raised);
		long version = scripted.Client.WorkspaceFolders.Version;

		Assert.IsFalse(await scripted.Client.AddWorkspaceFolderAsync(TestPaths.Root, CancellationToken.None).ConfigureAwait(false));
		Assert.IsFalse(await scripted.Client.RemoveWorkspaceFolderAsync(FolderPath("absent"), CancellationToken.None).ConfigureAwait(false));

		Assert.AreEqual(version, scripted.Client.WorkspaceFolders.Version);
		Assert.AreEqual(0, Volatile.Read(ref raised));
		Assert.DoesNotContain("didChangeWorkspaceFolders", scripted.Server.Recording.GetWrittenText());
	}

	[TestMethod]
	public async Task WorkspaceFolderChanges_ForAnInvalidPath_Throw()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [TestPaths.Root]).ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ArgumentException>(() => scripted.Client.AddWorkspaceFolderAsync(" ", CancellationToken.None))
			.ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ArgumentException>(() => scripted.Client.AddWorkspaceFolderAsync("relative/folder", CancellationToken.None))
			.ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ArgumentNullException>(() => scripted.Client.RemoveWorkspaceFolderAsync(null!, CancellationToken.None))
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task WorkspaceFolderChanges_AfterDisposal_ThrowObjectDisposedException()
	{
		ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [TestPaths.Root]).ConfigureAwait(false);
		await scripted.DisposeAsync().ConfigureAwait(false);

		await Assert
			.ThrowsExactlyAsync<ObjectDisposedException>(() => scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None))
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task WorkspaceFolders_OfAFolderlessSession_AnswersNullAsInitializeStatesIt()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: []).ConfigureAwait(false);
		Assert.IsNull(scripted.Session.RpcTarget!.WorkspaceFolders());
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_AnswersTheServersWorkspaceFoldersRequestWithTheCurrentFolders()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [TestPaths.Root]).ConfigureAwait(false);

		await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false);

		WorkspaceFolder[] answered = scripted.Session.RpcTarget!.WorkspaceFolders()!;

		Assert.AreSequenceEqual(
			[FileUriConversion.FromPath(TestPaths.Root), FileUriConversion.FromPath(FolderPath("second"))],
			[.. answered.Select(static folder => folder.Uri)]
		);
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_StartsTheNextSessionWithTheFoldersAsTheyStand()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync(workspaceRootFolderPaths: [TestPaths.Root]).ConfigureAwait(false);

		await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false);
		await scripted.Client.RemoveWorkspaceFolderAsync(TestPaths.Root, CancellationToken.None).ConfigureAwait(false);
		await scripted.RestartAsync().ConfigureAwait(false);

		JsonElement initializeParameters = ReadWrittenParameters(scripted.Server.Recording, "initialize");

		Assert.AreSequenceEqual(
			[FileUriConversion.FromPath(FolderPath("second"))],
			WorkspaceFolderUris(initializeParameters.GetProperty("workspaceFolders"))
		);

		Assert.AreEqual(FileUriConversion.FromPath(FolderPath("second")), initializeParameters.GetProperty("rootUri").GetString());
	}

	[TestMethod]
	public async Task AddWorkspaceFolderAsync_WhileTheConnectionIsNotReady_KeepsTheFolderForTheNextSession()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(initializeResultJson: FolderChangesCapabilitiesJson, workspaceRootFolderPaths: [TestPaths.Root])
			.ConfigureAwait(false);

		Assert.IsTrue(scripted.Client.TryMarkConnectionUnhealthy(scripted.Generation));

		Assert.IsTrue(await scripted.Client.AddWorkspaceFolderAsync(FolderPath("second"), CancellationToken.None).ConfigureAwait(false));
		Assert.DoesNotContain("didChangeWorkspaceFolders", scripted.Server.Recording.GetWrittenText());

		await scripted.RestartAsync(FolderChangesCapabilitiesJson).ConfigureAwait(false);

		JsonElement initializeParameters = ReadWrittenParameters(scripted.Server.Recording, "initialize");

		Assert.AreEqual(2, initializeParameters.GetProperty("workspaceFolders").GetArrayLength());
	}

	[TestMethod]
	public async Task Handshake_AfterAFolderJoinedWhileItRan_TellsTheServerOnceItIsReady()
	{
		var attempts = new List<ScriptedStartupAttempt>();

		LanguageServerClient client = CreateScriptedStartupClient(
			attempts,
			options: null,
			beforeInitializeRequest: null,
			logger: null,
			hooks: null,
			testHooks: null,
			serverMessageGate: null,
			workspaceRootFolderPaths: [TestPaths.Root],
			answerShutdown: true,
			connect: null
		);

		try
		{
			Task<LanguageServerStartupResult> startTask = client.EnsureStartedAsync(CancellationToken.None);

			await TestPolling
				.UntilAsync(() => attempts.Count > 0, TimeSpan.FromSeconds(5), "The scripted startup attempt should begin.")
				.ConfigureAwait(false);

			ScriptedStartupAttempt attempt = attempts[0];
			int requestId = await WaitForRequestIdAsync(attempt.Recording).ConfigureAwait(false);

			// The initialize request carried one folder; this one joins before the server answers.
			Assert.IsTrue(await client.AddWorkspaceFolderAsync(FolderPath("late"), CancellationToken.None).ConfigureAwait(false));
			Assert.DoesNotContain("didChangeWorkspaceFolders", attempt.Recording.GetWrittenText());

			attempt.Responses.Push(JsonRpcFrameTestHelpers.BuildResultResponse(requestId, FolderChangesCapabilitiesJson));

			Assert.IsTrue((await startTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false)).Succeeded);

			await TestPolling
				.UntilAsync(
					() => attempt.Recording.GetWrittenText().Contains("workspace/didChangeWorkspaceFolders", StringComparison.Ordinal),
					TestPolling.DefaultTimeout,
					"The handshake should tell the server of the folder that joined while it ran."
				)
				.ConfigureAwait(false);

			JsonElement change = ReadWrittenParameters(attempt.Recording, "workspace/didChangeWorkspaceFolders").GetProperty("event");

			Assert.AreSequenceEqual([FileUriConversion.FromPath(FolderPath("late"))], WorkspaceFolderUris(change.GetProperty("added")));

			Assert.AreEqual(
				1,

				JsonRpcFrameTestHelpers
					.ExtractWrittenMessages(attempt.Recording.GetWrittenText())
					.Count(message => message.Method == "workspace/didChangeWorkspaceFolders")
			);
		}
		finally
		{
			await client.DisposeAsync().ConfigureAwait(false);
		}
	}
}
