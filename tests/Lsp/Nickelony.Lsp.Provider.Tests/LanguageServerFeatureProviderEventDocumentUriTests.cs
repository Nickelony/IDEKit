using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using static Nickelony.Lsp.Provider.Tests.DiagnosticsTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the document URI that the provider's document-scoped events carry.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderEventDocumentUriTests
{
	[TestMethod]
	public async Task PublishDiagnostics_ForAnOpenDocument_RaisesTheUriTheHostOpenedItWith()
	{
		DocumentUri hostDocumentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var raisedUris = new List<DocumentUri>();

		provider.DiagnosticsUpdated += (_, eventArgs) =>
		{
			lock (raisedUris)
				raisedUris.Add(eventArgs.DocumentUri);
		};

		provider.OpenDocument(hostDocumentUri, "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: TestPaths.Script("test.test"), version: 1, startCharacter: 6, endCharacter: 11, message: "Warning.")
		);

		lock (raisedUris)
			Assert.AreSequenceEqual([hostDocumentUri], raisedUris);
	}

	[TestMethod]
	public async Task PublishDiagnostics_AfterASecondOpenSpelledInAnotherCase_RaisesTheLatestOpenUri()
	{
		if (!TestPaths.PathComparison.IgnoreCase)
			Assert.Inconclusive("Two spellings of one path differ in case only on a platform that ignores case.");

		DocumentUri firstDocumentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));
		DocumentUri secondDocumentUri = TestDocumentUris.Of(TestPaths.Script("TEST.test"));

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var raisedUris = new List<DocumentUri>();

		provider.DiagnosticsUpdated += (_, eventArgs) =>
		{
			lock (raisedUris)
				raisedUris.Add(eventArgs.DocumentUri);
		};

		provider.OpenDocument(firstDocumentUri, "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		provider.OpenDocument(secondDocumentUri, "local value = 1");

		// The second open sends nothing, because the content is unchanged, so a request through the same lane marks
		// the point where its synchronization has run.
		await provider.GetHoverAsync(
			filePath: TestPaths.Script("test.test"),
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		client.PublishDiagnostics(CreateDiagnostics(filePath: TestPaths.Script("test.test"), version: 1, startCharacter: 6, endCharacter: 11, message: "Warning."));

		lock (raisedUris)
			Assert.AreSequenceEqual([secondDocumentUri], raisedUris);
	}

	[TestMethod]
	public async Task PublishDiagnostics_ForADocumentTrackedOnlyByARequest_RaisesTheRequestsDocumentUri()
	{
		string filePath = TestPaths.Script("test.test");
		DocumentUri requestDocumentUri = TestDocumentUris.Of(filePath);

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var raisedUris = new List<DocumentUri>();

		provider.DiagnosticsUpdated += (_, eventArgs) =>
		{
			lock (raisedUris)
				raisedUris.Add(eventArgs.DocumentUri);
		};

		await provider.GetHoverAsync(
			filePath,
			documentText: "local value = 1",
			position: new TextPosition(0, 0),
			cancellationToken: TestContext.CancellationToken
		);

		client.PublishDiagnostics(CreateDiagnostics(filePath, version: 1, startCharacter: 6, endCharacter: 11, message: "Warning."));

		lock (raisedUris)
			Assert.AreSequenceEqual([requestDocumentUri], raisedUris);
	}

	[TestMethod]
	public async Task SemanticTokensUpdated_ForAnOpenDocument_RaisesTheUriTheHostOpenedItWith()
	{
		DocumentUri hostDocumentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var raisedUri = new TaskCompletionSource<DocumentUri>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) => raisedUri.TrySetResult(eventArgs.DocumentUri);

		provider.OpenDocument(hostDocumentUri, "local value = 1");

		Task completedTask = await Task.WhenAny(raisedUri.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(raisedUri.Task, completedTask);
		Assert.AreSame(hostDocumentUri, await raisedUri.Task.ConfigureAwait(false));
	}

	[TestMethod]
	public async Task PublishDiagnostics_AfterACaseOnlyRename_RaisesTheNewSpellingAndSendsNothingToTheServer()
	{
		DocumentUri oldDocumentUri = TestDocumentUris.Of(TestPaths.Script("Test.test"));
		DocumentUri newDocumentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, TestOptions.CaseInsensitive);

		var raisedUris = new List<DocumentUri>();

		provider.DiagnosticsUpdated += (_, eventArgs) =>
		{
			lock (raisedUris)
				raisedUris.Add(eventArgs.DocumentUri);
		};

		provider.OpenDocument(oldDocumentUri, "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(oldDocumentUri, newDocumentUri, "local value = 1");
		await provider.WaitForBackgroundTasksAsync();

		// The server holds the document under the spelling it was opened with, so its payload names that spelling.
		client.PublishDiagnostics(
			CreateDiagnostics(filePath: TestPaths.Script("Test.test"), version: 1, startCharacter: 6, endCharacter: 11, message: "Warning.")
		);

		lock (raisedUris)
			Assert.AreSequenceEqual([newDocumentUri], raisedUris);

		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/didOpen"));
		Assert.AreEqual(0, client.GetSentMethodCount("textDocument/didClose"));
	}

	[TestMethod]
	public async Task RenameDocument_RaisesTheRenamedPayloadsUnderTheNewHostUri()
	{
		DocumentUri oldDocumentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));
		DocumentUri newDocumentUri = TestDocumentUris.Of(TestPaths.Script("renamed.test"));

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var renamedUri = new TaskCompletionSource<DocumentUri>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.OpenDocument(oldDocumentUri, "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: TestPaths.Script("test.test"), version: 1, startCharacter: 6, endCharacter: 11, message: "Warning.")
		);

		provider.DiagnosticsUpdated += (_, eventArgs) => renamedUri.TrySetResult(eventArgs.DocumentUri);
		provider.RenameDocument(oldDocumentUri, newDocumentUri, "local value = 1");

		Task completedTask = await Task.WhenAny(renamedUri.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(renamedUri.Task, completedTask);
		Assert.AreSame(newDocumentUri, await renamedUri.Task.ConfigureAwait(false));

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: TestPaths.Script("renamed.test"), version: 1, startCharacter: 6, endCharacter: 11, message: "Warning.")
		);

		IReadOnlyList<Diagnostic> diagnostics = provider.GetDiagnosticsSnapshot(newDocumentUri).Diagnostics;
		Assert.HasCount(1, diagnostics);
	}

	public required TestContext TestContext { get; set; }
}
