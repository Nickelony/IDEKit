using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the provider follows the <c>openClose</c> option of <c>textDocumentSync</c>, and the save that reaches
/// a server without it.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderOpenCloseTests
{
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidCloseMethod = "textDocument/didClose";
	private const string DidSaveMethod = "textDocument/didSave";
	private const string HoverMethod = "textDocument/hover";
	private const string SemanticTokensMethod = "textDocument/semanticTokens/full";

	private static readonly string s_workspaceRoot = TestPaths.Root;
	private static readonly string s_filePath = TestPaths.Script("test.test");

	[TestMethod]
	public async Task OpenDocument_AServerThatDeclinedTheOpenAndClose_ReceivesNoDidOpenAndStillGetsTheRefresh()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsDidOpenClose = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["variable"],
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");

		// The refresh that an open starts is the barrier that proves the open ran, and it names the document by its URI.
		Assert.IsTrue(await client.WaitForMethodCountAsync(SemanticTokensMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreSequenceEqual([SemanticTokensMethod], client.GetSentMethodNames());

		JsonElement textDocument = client.GetLastRequestParameters(SemanticTokensMethod).GetProperty("textDocument");

		Assert.AreEqual(FileUriConversion.FromPath(s_filePath), textDocument.GetProperty("uri").GetString());
	}

	[TestMethod]
	[DataRow(null, DisplayName = "A server whose capabilities do not say")]
	[DataRow(true, DisplayName = "A server that asked for the open and close")]
	public async Task OpenDocument_AServerThatDidNotDeclineTheOpenAndClose_ReceivesDidOpenAndDidClose(bool? openClose)
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidOpenClose = openClose };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		provider.CloseDocument(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 1, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task CloseDocument_AServerThatDeclinedTheOpenAndClose_ReceivesNoDidClose()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsDidOpenClose = false,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["variable"],
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(SemanticTokensMethod, 1, TestPolling.DefaultTimeout));

		provider.CloseDocument(TestDocumentUris.Of(s_filePath));

		await provider.WaitForBackgroundTasksAsync();

		Assert.AreEqual(0, client.GetSentMethodCount(DidCloseMethod));
		Assert.IsFalse(client.GetSentMethodNames().Contains(DidOpenMethod));
	}

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental)]
	[DataRow(TextDocumentSyncKind.Full)]
	public async Task UpdateDocument_AServerThatDeclinedTheOpenAndClose_ReceivesTheChangeForTheDocument(TextDocumentSyncKind kind)
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidOpenClose = false, TextDocumentSyncKind = kind };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 2");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidChangeMethod, 1, TestPolling.DefaultTimeout));
		Assert.AreSequenceEqual([DidChangeMethod], client.GetSentMethodNames());

		JsonElement parameters = client.GetLastNotificationParameters(DidChangeMethod);

		Assert.AreEqual(FileUriConversion.FromPath(s_filePath), parameters.GetProperty("textDocument").GetProperty("uri").GetString());
	}

	[TestMethod]
	public async Task UpdateDocument_AServerThatDeclinedTheOpenAndTheChanges_ReceivesNoNotification()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidOpenClose = false, TextDocumentSyncKind = TextDocumentSyncKind.None };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local value = 2");

		await provider.GetHoverAsync(s_filePath, "local value = 2", new TextPosition(0, 0));

		Assert.AreSequenceEqual([HoverMethod], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetHoverAsync_AServerThatDeclinedTheOpenAndClose_IsAskedAboutTheDocumentByItsUri()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidOpenClose = false };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		await provider.GetHoverAsync(s_filePath, "local value = 1", new TextPosition(0, 0));

		Assert.AreSequenceEqual([HoverMethod], client.GetSentMethodNames());

		JsonElement textDocument = client.GetLastRequestParameters(HoverMethod).GetProperty("textDocument");

		Assert.AreEqual(FileUriConversion.FromPath(s_filePath), textDocument.GetProperty("uri").GetString());
	}

	[TestMethod]
	public async Task MarkDocumentSaved_AServerThatDeclinedTheOpenAndClose_StillReceivesDidSaveWhenItAskedForIt()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsDidOpenClose = false,
			SupportsDidSave = true,
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["variable"],
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync(SemanticTokensMethod, 1, TestPolling.DefaultTimeout));

		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidSaveMethod, 1, TestPolling.DefaultTimeout));
		Assert.IsFalse(client.GetSentMethodNames().Contains(DidOpenMethod));
	}

	[TestMethod]
	public async Task MarkDocumentSaved_WhenTheSendFails_MarksTheProviderUnavailable()
	{
		using var client = new FakeStatefulLanguageServerClient { SupportsDidSave = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(() => provider.State == LanguageServerFeatureProviderState.Ready, TestPolling.DefaultTimeout)
		);

		client.ThrowIOExceptionOnNextDidSave = true;
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(() => provider.State == LanguageServerFeatureProviderState.Unavailable, TestPolling.DefaultTimeout)
		);
	}
}
