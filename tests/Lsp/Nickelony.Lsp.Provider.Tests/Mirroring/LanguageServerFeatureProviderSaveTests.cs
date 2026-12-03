using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the save a host reports to the provider: when it reaches the server, what it carries, and where it sits
/// among the changes.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderSaveTests
{
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidSaveMethod = "textDocument/didSave";
	private const string DidCloseMethod = "textDocument/didClose";

	private static readonly string s_workspaceRoot = TestPaths.Root;
	private static readonly string s_filePath = TestPaths.Script("test.test");

	[TestMethod]
	public async Task MarkDocumentSaved_AServerThatAskedForSaves_ReceivesDidSaveWithoutTheText()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));

		JsonElement parameters = client.GetLastNotificationParameters(DidSaveMethod);

		Assert.AreEqual(FileUriConversion.FromPath(s_filePath), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.IsFalse(parameters.TryGetProperty("text", out _));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_AServerThatAskedForTheText_ReceivesTheTrackedText()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true, DidSaveIncludesText = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 2");
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreEqual("local value = 2", client.GetLastNotificationParameters(DidSaveMethod).GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_AServerThatAskedForNoSave_ReceivesNothing()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = false };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidSaveMethod));
		Assert.AreSequenceEqual([DidOpenMethod], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_ADocumentTheProviderDoesNotTrack_SendsNothingAndStartsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidSaveMethod));
		Assert.AreEqual(0, client.StartCallCount);
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_ADocumentTheHostClosed_SendsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.CloseDocument(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidSaveMethod));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_AfterTheSessionWasLost_SendsNothing()
	{
		using var logger = new RecordingLogger();
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client, logger: logger);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		client.RaiseConnectionUnavailable();
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidSaveMethod));

		// The lost session left no open copy for the save to name, so it declines before it tries to send, and no failed send is logged.
		Assert.IsFalse(logger.Messages.Any(message => message.Contains("Document save", StringComparison.Ordinal)));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_WhileAChangeIsStillBeingSent_ReachesTheServerAfterTheChange()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true, TextDocumentSyncKind = TextDocumentSyncKind.Full };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		client.BlockNextChangeNotification();

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 2");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidChangeMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		// The change is still in flight, and the save waits behind it in the document's lane. The held change keeps its background task
		// pending, so only the window can show that the save has not been sent.
		Assert.IsFalse(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.AbsenceWindow));

		client.ReleaseChangeNotification();

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreSequenceEqual([DidOpenMethod, DidChangeMethod, DidSaveMethod], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_CalledRightAfterUpdateDocument_ReachesTheServerAfterTheChange()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true, DidSaveIncludesText = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 2");
		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 3");

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));

		string[] methods = client.GetSentMethodNames();

		Assert.AreEqual(DidSaveMethod, methods[^1]);
		Assert.AreEqual(1, methods.Count(method => method == DidSaveMethod));
		Assert.AreEqual("local value = 3", client.GetLastNotificationParameters(DidSaveMethod).GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_BeforeTheOpenReachesTheServer_ReachesItAfterTheOpen()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		client.BlockNextOpenNotification();

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		// The blocked open keeps its background task pending, so only the window can show that the save has not been sent.
		Assert.IsFalse(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.AbsenceWindow));

		client.ReleaseOpenNotification();

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreSequenceEqual([DidOpenMethod, DidSaveMethod], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_WhileTheOpenWaitsForTheConnection_ReachesTheServerAfterTheOpen()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		client.BlockNextEnsureStartedAsync();

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		// Neither call reached the server, because the connection is still starting, and the save did not overtake the open. The blocked
		// start keeps both background tasks pending, so only the window can show that nothing has been sent.
		Assert.IsFalse(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.AbsenceWindow));
		Assert.IsEmpty(client.GetSentMethodNames());

		client.ReleaseEnsureStartedAsync();

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreSequenceEqual([DidOpenMethod, DidSaveMethod], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_ForEachSave_SendsOneNotification()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 2, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(2, client.GetSentMethodCount(DidSaveMethod));
	}

	[TestMethod]
	public void MarkDocumentSaved_AfterDisposal_DoesNothing()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.Dispose();
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsFalse(client.GetSentMethodNames().Contains(DidSaveMethod));
	}

	[TestMethod]
	public void MarkDocumentSaved_NullId_Throws()
	{
		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		Assert.ThrowsExactly<ArgumentNullException>(() => provider.MarkDocumentSaved(null!));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_AnIdThatIsNotALocalPath_SendsNothing()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.MarkDocumentSaved(TestDocumentUris.Of("not a path"));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidSaveMethod));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_ARenamedDocument_IsSavedUnderItsNewPath()
	{
		string renamedPath = TestPaths.Script("renamed.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.RenameDocument(TestDocumentUris.Of(s_filePath), TestDocumentUris.Of(renamedPath), "local value = 1");

		provider.MarkDocumentSaved(TestDocumentUris.Of(renamedPath));
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(1, client.GetSentMethodCount(DidSaveMethod));

		JsonElement parameters = client.GetLastNotificationParameters(DidSaveMethod);

		Assert.AreEqual(FileUriConversion.FromPath(renamedPath), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
	}
}
