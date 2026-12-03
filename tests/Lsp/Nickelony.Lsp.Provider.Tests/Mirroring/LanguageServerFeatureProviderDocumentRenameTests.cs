using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text.Diagnostics;
using static Nickelony.Lsp.Provider.Tests.DiagnosticsTestHelpers;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers renaming a document: its payloads, leases and diagnostics follow the new path.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderDocumentRenameTests
{
	[TestMethod]
	public async Task RenameDocument_RenamesDiagnosticsAndSemanticTokensToNewPath()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("renamed.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var semanticTokensChanged = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		var semanticTokensChangedForNewPath = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(
			TaskCreationOptions.RunContinuationsAsynchronously
		);

		provider.SemanticTokensChanged += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, oldFilePath))
				semanticTokensChanged.TrySetResult(eventArgs.Tokens);
			else if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, newFilePath))
				semanticTokensChangedForNewPath.TrySetResult(eventArgs.Tokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), content);

		Task completedTask = await Task.WhenAny(semanticTokensChanged.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(semanticTokensChanged.Task, completedTask);

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: oldFilePath, version: 1, startCharacter: 6, endCharacter: 11, message: "Current warning.")
		);

		Assert.HasCount(1, provider.GetDiagnostics(TestDocumentUris.Of(oldFilePath)).Diagnostics);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(oldFilePath)).Tokens);

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));

		// The rename renames the cached tokens to the new path and announces them for that path without
		// waiting for the fresh server response.
		Task newPathCompletedTask = await Task.WhenAny(
				semanticTokensChangedForNewPath.Task,
				Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);

		Assert.AreSame(semanticTokensChangedForNewPath.Task, newPathCompletedTask);

		IReadOnlyList<SemanticToken> renamedTokens = await semanticTokensChangedForNewPath.Task.ConfigureAwait(false);

		Assert.HasCount(1, renamedTokens);
		Assert.AreEqual(6, renamedTokens[0].Range.Offset);
		Assert.AreEqual("variable", renamedTokens[0].Type);

		Assert.IsEmpty(provider.GetDiagnostics(TestDocumentUris.Of(oldFilePath)).Diagnostics);
		Assert.IsEmpty(provider.GetSemanticTokens(TestDocumentUris.Of(oldFilePath)).Tokens);
		Assert.HasCount(1, provider.GetDiagnostics(TestDocumentUris.Of(newFilePath)).Diagnostics);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(newFilePath)).Tokens);

		Assert.AreSequenceEqual(
			["textDocument/didOpen", "textDocument/semanticTokens/full", "textDocument/didClose", "textDocument/didOpen"],
			client.GetSentMethodNames()
		);
	}

	[TestMethod]
	public async Task RenameDocument_ContentChangingRename_ClearsThenRefreshesTheNewPath()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("renamed.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var semanticTokensChanged = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var clearedTokensChanged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var refreshedTokensChanged = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensChanged += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, oldFilePath))
			{
				semanticTokensChanged.TrySetResult(eventArgs.Tokens);
			}
			else if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, newFilePath))
			{
				if (eventArgs.Tokens.Count == 0)
					clearedTokensChanged.TrySetResult(true);
				else
					refreshedTokensChanged.TrySetResult(eventArgs.Tokens);
			}
		};

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), "local value = 1");

		Task completedTask = await Task.WhenAny(semanticTokensChanged.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(semanticTokensChanged.Task, completedTask);

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: oldFilePath, version: 1, startCharacter: 6, endCharacter: 11, message: "Current warning.")
		);

		Assert.HasCount(1, provider.GetDiagnostics(TestDocumentUris.Of(oldFilePath)).Diagnostics);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(oldFilePath)).Tokens);

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), "local value = 2");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));

		// The content-changing rename first clears the cached tokens for the new path and announces the empty set.
		Task clearedCompletedTask = await Task.WhenAny(
				clearedTokensChanged.Task,
				Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);

		Assert.AreSame(clearedTokensChanged.Task, clearedCompletedTask);

		// Because the content changed, the rename behaves like an ordinary open and refreshes the new path, which
		// then announces the freshly fetched tokens; the old path reports nothing.
		Task refreshedCompletedTask = await Task.WhenAny(
				refreshedTokensChanged.Task,
				Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			)
			.ConfigureAwait(false);

		Assert.AreSame(refreshedTokensChanged.Task, refreshedCompletedTask);

		Assert.IsEmpty(provider.GetDiagnostics(TestDocumentUris.Of(oldFilePath)).Diagnostics);
		Assert.IsEmpty(provider.GetSemanticTokens(TestDocumentUris.Of(oldFilePath)).Tokens);
		Assert.IsEmpty(provider.GetDiagnostics(TestDocumentUris.Of(newFilePath)).Diagnostics);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(newFilePath)).Tokens);
	}

	[TestMethod]
	public async Task RenameDocument_CaseOnlyRename_FollowsHostPathIdentity()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("Test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), content);

		if (!LocalPathComparisonPolicy.ForCurrentPlatform.IgnoreCase)
		{
			// On case-sensitive hosts the rename is observable: the server sees the close and the reopen.
			Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));
			Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));
		}
		else
		{
			// On case-insensitive hosts a case-only rename is the same tracked document, so the
			// provider must not send rename traffic; the identity check is synchronous, so nothing can
			// arrive later either.
			Assert.IsFalse(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TimeSpan.FromMilliseconds(250)));
			Assert.AreEqual(1, client.GetSentMethodCount("textDocument/didOpen"));
		}
	}

	[TestMethod]
	public async Task RenameDocument_PreservesOpenLeaseCountsAcrossMultipleTabs()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("renamed.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), content);
		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));

		provider.CloseDocument(TestDocumentUris.Of(newFilePath));
		Assert.IsFalse(await client.WaitForMethodCountAsync("textDocument/didClose", 2, TimeSpan.FromMilliseconds(250)));

		provider.CloseDocument(TestDocumentUris.Of(newFilePath));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 2, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task RenameDocument_UpdateOnNewPath_WaitsForRenameReopenToFinish()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("renamed.test");

		const string originalContent = "local value = 1";
		const string updatedContent = "local value = 2";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = false };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), originalContent);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		client.BlockNextOpenNotification();

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), originalContent);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout));

		provider.UpdateDocument(TestDocumentUris.Of(newFilePath), updatedContent);
		Assert.IsFalse(await client.WaitForMethodCountAsync("textDocument/didChange", 1, TimeSpan.FromMilliseconds(250)));

		client.ReleaseOpenNotification();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didChange", 1, TestPolling.DefaultTimeout));

		Assert.AreSequenceEqual(
			["textDocument/didOpen", "textDocument/didClose", "textDocument/didOpen", "textDocument/didChange"],
			client.GetSentMethodNames()
		);
	}

	[TestMethod]
	public async Task RenameDocument_DisposeDuringBlockedRenameReopen_DoesNotRaiseDiagnosticsChangedForNewPath()
	{
		string workspaceRoot = TestPaths.Root;
		string oldFilePath = TestPaths.Script("test.test");
		string newFilePath = TestPaths.Script("renamed.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = false };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		int renamedDiagnosticsChangedCount = 0;

		provider.DiagnosticsChanged += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, newFilePath))
				renamedDiagnosticsChangedCount++;
		};

		provider.OpenDocument(TestDocumentUris.Of(oldFilePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		client.PublishDiagnostics(
			CreateDiagnostics(filePath: oldFilePath, version: 1, startCharacter: 6, endCharacter: 11, message: "Current warning.")
		);

		Assert.HasCount(1, provider.GetDiagnostics(TestDocumentUris.Of(oldFilePath)).Diagnostics);

		client.BlockNextOpenNotification();

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), content);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		provider.Dispose();
		client.ReleaseOpenNotification();

		// The released open is the last observed background task, so no callback can arrive once the provider has settled.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(0, renamedDiagnosticsChangedCount);
	}

	public required TestContext TestContext { get; set; }
}
