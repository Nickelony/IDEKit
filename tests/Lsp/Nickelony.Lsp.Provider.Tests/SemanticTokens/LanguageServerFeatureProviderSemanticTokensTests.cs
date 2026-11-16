using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how the provider requests, decodes, caches and refreshes semantic tokens.</summary>
[TestClass]
public sealed class LanguageServerFeatureProviderSemanticTokensTests
{
	[TestMethod]
	public async Task SemanticTokensRefreshRequested_RefreshesTheTrackedDocument()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var semanticTokensUpdated = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				semanticTokensUpdated.TrySetResult(eventArgs.SemanticTokens);
		};

		await provider.GetHoverAsync(filePath, content, new TextPosition(0, 0));

		client.RaiseSemanticTokensRefreshRequested();

		Task completedTask = await Task.WhenAny(semanticTokensUpdated.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(semanticTokensUpdated.Task, completedTask);

		IReadOnlyList<SemanticToken> semanticTokens = await semanticTokensUpdated.Task.ConfigureAwait(false);

		Assert.HasCount(1, semanticTokens);
		Assert.AreEqual("variable", semanticTokens[0].Type);

		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/hover", "textDocument/semanticTokens/full"], client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task AnUnrelatedRegistrationWhileTheTokensAreInFlight_KeepsTheAnswer()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var updated = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.SemanticTokensUpdated += (_, eventArgs) => updated.TrySetResult(eventArgs.SemanticTokens);

		client.BlockNextSemanticTokensFullRequest();
		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// A server registers a capability that has nothing to do with the token legend, as a dynamic registration does.
		client.SupportsCompletion = true;
		client.CompletionTriggerCharacters = ["."];

		client.RaiseNegotiatedCapabilitiesChanged();

		client.ReleaseSemanticTokensFullRequest();

		IReadOnlyList<SemanticToken> tokens = await updated
			.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.HasCount(1, tokens);
		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/semanticTokens/full"));
	}

	[TestMethod]
	public async Task ALegendThatChangesWhileTheTokensAreInFlight_DropsTheAnswerAndAsksAgainWithTheNewLegend()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		var updates = new List<IReadOnlyList<SemanticToken>>();

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (updates)
				updates.Add(eventArgs.SemanticTokens);
		};

		client.BlockNextSemanticTokensFullRequest();
		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// The token types are numbered by the legend, so an answer numbered by the old legend would decode as other types.
		client.SemanticTokenTypes = ["keyword", "variable"];
		client.RaiseNegotiatedCapabilitiesChanged();

		client.ReleaseSemanticTokensFullRequest();

		// Nothing restarted the session, so no replay refreshes the document: the provider asks again, and the new answer decodes with the new legend.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		lock (updates)
		{
			Assert.HasCount(1, updates);
			Assert.AreEqual("keyword", updates[0][0].Type);
		}
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_SupersededRequest_AppliesOnlyTheFreshResponse()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 0 }, resultId = "tokens-1" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var semanticTokenUpdates = new List<IReadOnlyList<SemanticToken>>();
		var initialUpdate = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var freshUpdate = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (!LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				return;

			lock (semanticTokenUpdates)
				semanticTokenUpdates.Add(eventArgs.SemanticTokens);

			if (!initialUpdate.Task.IsCompleted)
				initialUpdate.TrySetResult(eventArgs.SemanticTokens);
			else
				freshUpdate.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		Task initialCompletedTask = await Task.WhenAny(initialUpdate.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);

		Assert.AreSame(initialUpdate.Task, initialCompletedTask);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);

		// Two refreshes are in flight while both full-token requests are parked on their response
		// gates: the second refresh supersedes (cancels) the first before either response arrives.
		// Each gate pins its request's response so the assertion cannot depend on resume order.
		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { data = new[] { 0, 7, 2, 0, 0 }, resultId = "tokens-2" }));

		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { data = new[] { 0, 9, 3, 0, 0 }, resultId = "tokens-3" }));

		client.RaiseSemanticTokensRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout));

		client.RaiseSemanticTokensRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 3, TestPolling.DefaultTimeout));

		// Releasing the gates resumes the superseded request first; it must discard its response, then
		// the fresh request applies its own.
		client.ReleaseSemanticTokensFullRequest();
		client.ReleaseSemanticTokensFullRequest();

		Task freshCompletedTask = await Task.WhenAny(freshUpdate.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(freshUpdate.Task, freshCompletedTask);

		IReadOnlyList<SemanticToken> freshTokens = await freshUpdate.Task.ConfigureAwait(false);

		Assert.HasCount(1, freshTokens);
		Assert.AreEqual(9, freshTokens[0].Range.Offset);
		Assert.AreEqual(3, freshTokens[0].Range.Length);

		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);
		Assert.AreEqual(9, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens[0].Range.Offset);

		// The superseded refresh has finished once the provider holds no pending background task, and it raised nothing.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		lock (semanticTokenUpdates)
			Assert.HasCount(2, semanticTokenUpdates);
	}

	[TestMethod]
	public async Task OpenDocument_DisposeDuringInFlightSemanticTokensRequest_DoesNotRaiseSemanticTokensUpdated()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.BlockNextSemanticTokensFullRequest();

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var semanticTokensUpdated = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) => semanticTokensUpdated.TrySetResult(eventArgs.SemanticTokens);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		provider.Dispose();
		client.ReleaseSemanticTokensFullRequest();

		// The refresh ends once it sees the disposal, and the answer it held is discarded.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.IsFalse(semanticTokensUpdated.Task.IsCompleted);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshResponseWithoutTokenStream_KeepsTheCachedTokensAndAsksAgainForTheSameVersion()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 0 }, resultId = "tokens-1" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var semanticTokenUpdates = new List<IReadOnlyList<SemanticToken>>();
		var initialUpdate = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (!LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				return;

			lock (semanticTokenUpdates)
				semanticTokenUpdates.Add(eventArgs.SemanticTokens);

			initialUpdate.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		Task completedTask = await Task.WhenAny(initialUpdate.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(initialUpdate.Task, completedTask);

		// A response without a usable token stream (here no `data` member at all), which is also what a rejected request answers, keeps the
		// cached token set and raises no event.
		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { resultId = "tokens-without-data" }));

		client.RaiseSemanticTokensRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 9, 3, 0, 0 }, resultId = "tokens-2" }));
		client.ReleaseSemanticTokensFullRequest();

		lock (semanticTokenUpdates)
			Assert.HasCount(1, semanticTokenUpdates);

		Assert.AreEqual(6, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens[0].Range.Offset);

		// The document kept its version, so the refresh asks again and adopts the answer that arrives.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 3, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens[0].Range.Offset == 9,
				TestPolling.DefaultTimeout
			)
		);

		lock (semanticTokenUpdates)
			Assert.HasCount(2, semanticTokenUpdates);
	}

	[TestMethod]
	public async Task RequestThatSynchronizesNewText_RefreshesTheTokensForThatText()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// The hover carries newer text, so it synchronizes the document before it asks; the host's update with the same text then sends
		// nothing, so the refresh must come from the request's synchronization.
		await provider.GetHoverAsync(filePath, "local other = 1", new TextPosition(0, 6)).ConfigureAwait(false);
		provider.UpdateDocument(TestDocumentUris.Of(filePath), "local other = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		string[] methods = [.. client.GetSentMethodNames()];

		Assert.ContainsSingle(method => method == "textDocument/didChange", methods);
		Assert.IsGreaterThan(Array.IndexOf(methods, "textDocument/didChange"), Array.LastIndexOf(methods, "textDocument/semanticTokens/full"));
	}

	[TestMethod]
	public async Task SemanticTokensRefreshResponse_AfterTheNegotiatedSnapshotChanged_IsDroppedAndAskedAgainWithTheNewLegend()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 0 }, resultId = "tokens-1" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var semanticTokenUpdates = new List<IReadOnlyList<SemanticToken>>();
		var initialUpdate = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (!LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				return;

			lock (semanticTokenUpdates)
				semanticTokenUpdates.Add(eventArgs.SemanticTokens);

			initialUpdate.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		Task completedTask = await Task.WhenAny(initialUpdate.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(initialUpdate.Task, completedTask);

		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { data = new[] { 0, 9, 3, 0, 0 }, resultId = "tokens-2" }));

		client.RaiseSemanticTokensRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// The negotiated snapshot changes while the request is in flight, as it does when the connection restarts with another legend, so the
		// response cannot be decoded with the legend the refresh started from.
		client.SemanticTokenTypes = ["function"];
		client.ReleaseSemanticTokensFullRequest();

		// The provider drops the response and asks again, and the answer to that request decodes with the new legend.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 3, TestPolling.DefaultTimeout).ConfigureAwait(false));
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		lock (semanticTokenUpdates)
		{
			Assert.HasCount(2, semanticTokenUpdates);
			Assert.AreEqual("variable", semanticTokenUpdates[0][0].Type);
			Assert.AreEqual("function", semanticTokenUpdates[1][0].Type);
		}

		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);
		Assert.AreEqual(6, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens[0].Range.Offset);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshResponse_AfterTheNegotiatedSnapshotWasPublishedAgainWithTheSameLegend_IsDecodedAndStored()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 0 }, resultId = "tokens-1" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var initialUpdate = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				initialUpdate.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		Task completedTask = await Task.WhenAny(initialUpdate.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(initialUpdate.Task, completedTask);

		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { data = new[] { 0, 9, 3, 0, 0 }, resultId = "tokens-2" }));

		client.RaiseSemanticTokensRefreshRequested();
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// A restart that negotiates the same legend publishes a new snapshot with new list instances, and the legend that decodes the response is
		// the same one, so the response is not dropped.
		client.SemanticTokenTypes = ["variable"];
		client.ReleaseSemanticTokensFullRequest();

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);
		Assert.AreEqual(9, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens[0].Range.Offset);
	}

	[TestMethod]
	public async Task CloseDocument_CancelsInFlightSemanticTokensRequest_KeepsCachedTokens()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.BlockNextSemanticTokensFullRequest();

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		int semanticTokenUpdates = 0;

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				Interlocked.Increment(ref semanticTokenUpdates);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		// Close cancels the in-flight refresh, so the released response is discarded; wait for didClose, which
		// runs after the cancellation hook.
		provider.CloseDocument(TestDocumentUris.Of(filePath));
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didClose", 1, TestPolling.DefaultTimeout));

		client.ReleaseSemanticTokensFullRequest();

		// The refresh has discarded the response once the provider holds no pending background task.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(0, semanticTokenUpdates);
		Assert.IsEmpty(provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_RequestFailure_KeepsCachedSemanticTokens()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		var tokenUpdates = new List<IReadOnlyList<SemanticToken>>();
		var initialTokensUpdated = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (!LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				return;

			lock (tokenUpdates)
				tokenUpdates.Add(eventArgs.SemanticTokens);

			initialTokensUpdated.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);

		Task initialCompletedTask = await Task.WhenAny(initialTokensUpdated.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);

		Assert.AreSame(initialTokensUpdated.Task, initialCompletedTask);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);

		client.ThrowInvalidOperationOnNextRequestMethod = "textDocument/semanticTokens/full";
		client.RaiseSemanticTokensRefreshRequested();

		// The failed request is sent (second full request), and because it fails the refresh keeps the
		// last known token set instead of clearing the highlighting.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout));

		// The failed refresh has ended once the provider holds no pending background task, and it raised nothing.
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		lock (tokenUpdates)
			Assert.HasCount(1, tokenUpdates);

		IReadOnlyList<SemanticToken> cachedTokens = provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens;

		Assert.HasCount(1, cachedTokens);
		Assert.AreEqual("variable", cachedTokens[0].Type);

		Assert.AreSequenceEqual(
			["textDocument/didOpen", "textDocument/semanticTokens/full", "textDocument/semanticTokens/full"],
			client.GetSentMethodNames()
		);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshAfterDisposal_RunsWithACanceledToken()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		MirroredDocumentSnapshot document =
			provider.Composition.Documents.GetDocumentSnapshot(filePath) ?? throw new AssertFailedException("The opened document must be tracked.");

		provider.Dispose();

		// A refresh that reaches the coordinator after disposal must run with a canceled token.
		CancellationToken effectiveToken = CancellationToken.None;

		await provider
			.Composition.SemanticTokensSource.Requests.RunAsync(
				document,

				token =>
				{
					effectiveToken = token;
					return Task.FromResult(true);
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsTrue(effectiveToken.IsCancellationRequested);
	}

	[TestMethod]
	public async Task OpenDocument_SemanticTokenModifiers_AreDecodedFromTheLegend()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["variable"],
			SemanticTokenModifiers = ["declaration", "readonly"],
		};

		// The first token carries modifier bit 0, which the legend maps back to "declaration".
		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 1 }, resultId = "tokens-1" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var semanticTokensUpdated = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				semanticTokensUpdated.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		Task completedTask = await Task.WhenAny(semanticTokensUpdated.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(semanticTokensUpdated.Task, completedTask);

		IReadOnlyList<SemanticToken> semanticTokens = await semanticTokensUpdated.Task.ConfigureAwait(false);

		Assert.HasCount(1, semanticTokens);
		Assert.AreEqual("variable", semanticTokens[0].Type);

		Assert.AreSequenceEqual(["declaration"], [.. semanticTokens[0].Modifiers]);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_WithManyDocuments_BoundsTheConcurrentFanOut()
	{
		string workspaceRoot = TestPaths.Root;
		string[] filePaths = [.. Enumerable.Range(0, 6).Select(index => TestPaths.Script($"fanout_{index}.test"))];

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		foreach (string filePath in filePaths)
			provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		// Wait until every open-triggered refresh completed and cached its token set, so no in-flight
		// request can consume a fan-out gate queued below.
		await TestPolling
			.WaitForAsync(
				action: () => Task.FromResult(filePaths.All(filePath => provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens.Count > 0)),
				isSatisfied: static allCached => allCached,
				timeout: TestPolling.DefaultTimeout,
				failureMessage: "Expected every opened document to cache its semantic tokens.",
				describeLastResult: static allCached => $"allCached={allCached}"
			)
			.ConfigureAwait(false);

		// Park the next four requests - the fan-out bound - and trigger a refresh for all six documents.
		for (int i = 0; i < 4; i++)
			client.BlockNextSemanticTokensFullRequest();

		client.RaiseSemanticTokensRefreshRequested();

		// The double sends synchronously, so the four requests the bound admits are parked when the raise returns, and the remaining documents
		// wait on the bound itself: nothing else can go out before a permit is released.
		Assert.AreEqual(filePaths.Length + 4, client.GetSentMethodCount("textDocument/semanticTokens/full"));

		client.ReleaseSemanticTokensFullRequest();
		client.ReleaseSemanticTokensFullRequest();
		client.ReleaseSemanticTokensFullRequest();
		client.ReleaseSemanticTokensFullRequest();

		// Releasing the parked requests admits the remaining documents.
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", filePaths.Length + 6, TestPolling.DefaultTimeout));
	}

	[TestMethod]
	public async Task UpdateDocument_WhileSemanticTokensResponseIsStalled_DeliversChangeNotification()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.BlockNextSemanticTokensFullRequest();

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		// The first edit's token refresh is parked on its response gate; the next edit must still reach
		// the server instead of queuing behind the stalled semantic-token round trip.
		provider.UpdateDocument(TestDocumentUris.Of(filePath), "local value = 2");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didChange", 1, TestPolling.DefaultTimeout));

		provider.UpdateDocument(TestDocumentUris.Of(filePath), "local value = 3");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didChange", 2, TestPolling.DefaultTimeout));

		client.ReleaseSemanticTokensFullRequest();
	}

	[TestMethod]
	public async Task SemanticTokensResponse_AfterTheHostPublishedNewerText_StatesTheHostVersionOfTheTextItDescribes()
	{
		string filePath = TestPaths.Script("test.test");
		DocumentUri documentUri = TestDocumentUris.Of(filePath);

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		client.BlockNextSemanticTokensFullRequest(JsonSerializer.SerializeToElement(new { data = new[] { 0, 6, 5, 0, 0 }, resultId = "tokens-1" }));

		// The fake clock holds back the refresh of the changed text, so the answer for the first text is the one that lands.
		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, timeProvider: new FakeTimeProvider());

		var updates = new List<SemanticTokensUpdatedEventArgs>();

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			lock (updates)
				updates.Add(eventArgs);
		};

		provider.OpenDocument(documentUri, "local value = 1", documentVersion: 20);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		provider.UpdateDocument(documentUri, "x local value = 1", documentVersion: 30);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didChange", 1, TestPolling.DefaultTimeout));

		client.ReleaseSemanticTokensFullRequest();

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() =>
				{
					lock (updates)
						return updates.Count == 1;
				},

				TestPolling.DefaultTimeout
			)
		);

		// The set describes the text numbered 20, so the version is 20, although the host has published the text numbered 30 meanwhile.
		SemanticTokensUpdatedEventArgs update;

		lock (updates)
			update = updates[0];

		Assert.AreEqual(20L, update.Version);
		Assert.AreEqual(20L, provider.GetSemanticTokens(documentUri).Version);
		Assert.AreEqual(6, provider.GetSemanticTokens(documentUri).Tokens[0].Range.Offset);
	}

	[TestMethod]
	public async Task OpenDocument_OneSemanticTokenSubscriberExceptionDoesNotSuppressLaterSubscribers()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var observedTokens = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, _) => throw new InvalidOperationException("Subscriber failure.");

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				observedTokens.TrySetResult(eventArgs.SemanticTokens);
		};

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		// A throwing subscriber is isolated: later subscribers still receive the token set.
		Task completedTask = await Task.WhenAny(observedTokens.Task, Task.Delay(TestPolling.DefaultTimeout)).ConfigureAwait(false);
		Assert.AreSame(observedTokens.Task, completedTask);

		IReadOnlyList<SemanticToken> semanticTokens = await observedTokens.Task.ConfigureAwait(false);

		Assert.HasCount(1, semanticTokens);
		Assert.AreEqual("variable", semanticTokens[0].Type);
	}

	[TestMethod]
	public async Task OpenDocument_SemanticTokensFullRequest_OmitsPreviousResultId()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		JsonElement parameters = client.GetLastRequestParameters("textDocument/semanticTokens/full");

		Assert.AreEqual(new Uri(filePath).AbsoluteUri, parameters.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.IsFalse(parameters.TryGetProperty("previousResultId", out _));
	}

	[TestMethod]
	public async Task OpenDocument_WithSemanticTokenLegendButNoFullSupport_DoesNotRequestSemanticTokens()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		const string content = "local value = 1";

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = false, SemanticTokenTypes = ["variable"] };

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Assert.DoesNotContain("textDocument/semanticTokens/full", client.GetSentMethodNames());
	}

	private static readonly int[] s_tokenData = [0, 6, 5, 0, 0];

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_AfterConnectionFailure_KeepsTokensAndRequestsFullRefresh()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient
		{
			SupportsSemanticTokensFull = true,
			SemanticTokenTypes = ["variable"],
			ThrowIOExceptionOnNextDidChange = true,
		};

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = s_tokenData, resultId = "tokens-1" }));

		client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement(new { data = s_tokenData, resultId = "tokens-2" }));

		using LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);
		var firstTokens = new TaskCompletionSource<IReadOnlyList<SemanticToken>>(TaskCreationOptions.RunContinuationsAsynchronously);

		provider.SemanticTokensUpdated += (_, eventArgs) =>
		{
			if (LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(eventArgs.DocumentUri.LocalPath, filePath))
				firstTokens.TrySetResult(eventArgs.SemanticTokens);
		};

		// An open lease keeps the document reachable for the refresh path after the reopen, and the
		// open also fetches the full token set.
		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");

		Task firstCompletedTask = await Task.WhenAny(firstTokens.Task, Task.Delay(TestPolling.DefaultTimeout, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(firstTokens.Task, firstCompletedTask);
		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);

		// The failed incremental update invalidates the tracked server synchronization: the reopened
		// document keeps its last decoded tokens, and the next refresh requests a full payload again.
		provider.UpdateDocument(TestDocumentUris.Of(filePath), "local value = 2");
		Assert.IsTrue(await client.WaitForNotificationAsync("textDocument/didChange", TestPolling.DefaultTimeout));

		// The failed send's recovery bookkeeping completes asynchronously relative to the recorded
		// notification, so re-issue the trigger until the provider re-establishes the document
		// instead of pinning one interleaving.
		await TestPolling.WaitForAsync(
			action: async () =>
			{
				await provider
					.GetHoverAsync(
						filePath,
						documentText: "local value = 2",
						position: new TextPosition(0, 0),
						cancellationToken: TestContext.CancellationToken
					)
					.ConfigureAwait(false);

				return client.GetSentMethodCount("textDocument/didOpen");
			},

			isSatisfied: static didOpenCount => didOpenCount >= 2,
			timeout: TestPolling.DefaultTimeout,
			failureMessage: "Expected the provider to re-establish the document after the connection failure.",
			describeLastResult: static didOpenCount => $"didOpenCount={didOpenCount}"
		);

		Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);

		// The reopen fetches the tokens of the document with a full request of its own, so only a request after it can come from the refresh.
		Assert.IsTrue(
			await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout),
			$"Sent methods: {string.Join(", ", client.GetSentMethodNames())}"
		);

		client.RaiseSemanticTokensRefreshRequested();

		Assert.IsTrue(
			await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 3, TestPolling.DefaultTimeout),
			$"Sent methods: {string.Join(", ", client.GetSentMethodNames())}"
		);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_AfterDispose_DoesNotSend()
	{
		string workspaceRoot = TestPaths.Root;
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };

		LanguageServerFeatureProvider provider = TestProviders.Create([workspaceRoot], client);

		provider.OpenDocument(TestDocumentUris.Of(filePath), "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		provider.Dispose();
		client.RaiseSemanticTokensRefreshRequested();

		// Disposal unsubscribes the client event, so a refresh published afterwards produces no traffic.
		Assert.IsFalse(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TimeSpan.FromMilliseconds(250)));
	}

	[TestMethod]
	public async Task RenameDocument_AndBackAgain_RefreshesWithAFullRequestBecauseTheServerReopenedTheDocument()
	{
		DocumentUri original = TestDocumentUris.Of(TestPaths.Script("test.test"));
		DocumentUri renamed = TestDocumentUris.Of(TestPaths.Script("renamed.test"));

		var requests = new List<string>();

		using var client = new FakeLanguageServerClient
		{
			ConnectionGeneration = 1,
			SupportsSemanticTokensFull = true,
			SupportsSemanticTokensDelta = true,
			SemanticTokenTypes = ["variable"],

			SendRequestHandler = (method, _, _) =>
			{
				lock (requests)
					requests.Add(method);

				return Task.FromResult<object?>(
					method == "textDocument/semanticTokens/full/delta"
						? null
						: new Protocol.SemanticTokensResponse([0, 6, 5, 0, 0]) { ResultId = $"r{requests.Count}" }
				);
			},
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		provider.OpenDocument(original, "local value = 1");
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		// The server closes and opens a document it is told is renamed, so the result id of the first open means nothing to the reopened one.
		provider.RenameDocument(original, renamed, "local value = 1");
		provider.RenameDocument(renamed, original, "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 3, TestPolling.DefaultTimeout));

		client.RaiseSemanticTokensRefreshRequested();

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 2, TestPolling.DefaultTimeout));
		await provider.WaitForBackgroundTasksAsync();

		lock (requests)
			Assert.DoesNotContain("textDocument/semanticTokens/full/delta", requests);
	}

	public required TestContext TestContext { get; set; }
}
