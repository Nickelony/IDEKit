using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers that a close takes effect in the order the host made its calls: an update the host made before the close
/// reaches the server before it, and before a save between them.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderCloseOrderTests
{
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidSaveMethod = "textDocument/didSave";
	private const string DidCloseMethod = "textDocument/didClose";

	private static readonly string s_workspaceRoot = TestPaths.Root;
	private static readonly string s_filePath = TestPaths.Script("test.test");

	[TestMethod]
	public async Task CloseDocument_AfterAnUpdateAndASave_SendsTheChangeBeforeTheSaveAndTheClose()
	{
		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsDidSave = true,
			DidSaveIncludesText = true,
			TextDocumentSyncKind = TextDocumentSyncKind.Full,
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "one");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		// The first change is held in flight, so the second update is still pending when the host saves and closes.
		client.BlockNextChangeNotification();

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "two");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidChangeMethod, 1, TestPolling.DefaultTimeout));

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "three");
		provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		provider.CloseDocument(TestDocumentUris.Of(s_filePath));

		client.ReleaseChangeNotification();

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidCloseMethod, 1, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual([DidOpenMethod, DidChangeMethod, DidChangeMethod, DidSaveMethod, DidCloseMethod], client.GetSentMethodNames());
		Assert.AreEqual("three", client.GetLastNotificationParameters(DidSaveMethod).GetProperty("text").GetString());
	}

	[TestMethod]
	public async Task CloseDocument_OfOneOfTwoLeases_StillDeliversTheUpdateTheHostMadeBeforeIt()
	{
		using var client = new FakeStatefulLanguageServerClient { TextDocumentSyncKind = TextDocumentSyncKind.Full };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "one");
		provider.OpenDocument(TestDocumentUris.Of(s_filePath), "one");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DidOpenMethod, 1, TestPolling.DefaultTimeout));

		await provider.WaitForBackgroundTasksAsync();

		client.BlockNextChangeNotification();

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "two");
		Assert.IsTrue(await client.WaitForMethodCountAsync(DidChangeMethod, 1, TestPolling.DefaultTimeout));

		provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "three");
		provider.CloseDocument(TestDocumentUris.Of(s_filePath));

		client.ReleaseChangeNotification();

		await provider.WaitForBackgroundTasksAsync();

		// The other lease keeps the server copy open, and it must hold the text the host last set.
		Assert.AreSequenceEqual([DidOpenMethod, DidChangeMethod, DidChangeMethod], client.GetSentMethodNames());

		JsonElement lastChange = client.GetLastNotificationParameters(DidChangeMethod).GetProperty("contentChanges")[0];

		Assert.AreEqual("three", lastChange.GetProperty("text").GetString());
	}
}
