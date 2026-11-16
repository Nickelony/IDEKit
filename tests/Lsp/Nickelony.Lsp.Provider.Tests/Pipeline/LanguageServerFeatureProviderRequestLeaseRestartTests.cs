using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a request whose document only the request's temporary lease holds when the connection
/// changes under it: the restart reopens the document on the new connection before the request retries,
/// and the lease release still closes it exactly once. A host open that lands while the replay is pending is retried
/// through the lifecycle and refreshes the replayed document without a second open.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRequestLeaseRestartTests
{
	private const string Content = "function spawn(room)\n  local a = 1\nend\n";

	private static readonly LanguageServerFeatureProviderOptions s_noIdleRetention = new() { MaxTrackedIdleDocuments = 0 };

	private static readonly JsonElement s_foldingRanges = JsonSerializer.SerializeToElement(new object[] { new { startLine = 0, endLine = 2 } });

	// The sent log starts over when the second connection starts, so it holds only what that connection received.
	private static void LogOnlyTheSecondConnection(FakeStatefulLanguageServerClient client)
	{
		client.BeforeReturningStartResult = () =>
		{
			if (client.StartCallCount == 2)
				client.ClearSentMessages();
		};
	}

	private static string UriOfEvery(FakeStatefulLanguageServerClient client, string method)
	{
		return string.Join(
			',',

			client
				.GetNotificationParameters(method)
				.Select(static parameters => parameters.GetProperty("textDocument").GetProperty("uri").GetString())
		);
	}

	[TestMethod]
	public async Task GetHoverAsync_ForADocumentOnlyTheRequestHolds_OpensItOnTheNewConnectionBeforeTheRetryAndClosesItAfterwards()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient
		{
			ThrowIOExceptionOnNextRequestMethod = "textDocument/hover",
			HoverResponse = JsonSerializer.SerializeToElement(new { contents = new { kind = "markdown", value = "Hover docs." } }),
		};

		LogOnlyTheSecondConnection(client);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_noIdleRetention);

		HoverInformation? hover = await provider
			.GetHoverAsync(filePath, documentText: Content, position: new TextPosition(0, 0), cancellationToken: TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsNotNull(hover);
		Assert.AreEqual(2, client.StartCallCount);

		// The request lease drops the document from the new connection once the retry answered, and no record stays behind.
		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/hover", "textDocument/didClose"], client.GetSentMethodNames());
		Assert.AreEqual(FileUriConversion.FromPath(filePath), UriOfEvery(client, "textDocument/didOpen"));
		Assert.IsNull(provider.GetTrackedSnapshot(filePath));
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_WhenTheHostClosesTheDocumentDuringTheRequest_ClosesItOnTheNewConnectionAfterTheRetry()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		var loss = new ScriptedConnectionLoss(client, heldRequests: 1);

		LogOnlyTheSecondConnection(client);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_noIdleRetention);

		provider.OpenDocument(TestDocumentUris.Of(filePath), Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		// The close drops the host's lease while the request still holds its own, so the close waits for the request's release.
		provider.CloseDocument(TestDocumentUris.Of(filePath));
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.IsNotNull(provider.GetTrackedSnapshot(filePath));

		loss.CutTheConnection();

		Assert.IsNotNull(await request.ConfigureAwait(false));
		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/foldingRange", "textDocument/didClose"], client.GetSentMethodNames());
		Assert.IsNull(provider.GetTrackedSnapshot(filePath));
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_WhenTwoRequestsHoldOneDocument_OpensItOnceAndClosesItAfterTheLastRelease()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		var loss = new ScriptedConnectionLoss(client, heldRequests: 2);

		LogOnlyTheSecondConnection(client);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_noIdleRetention);

		Task<IReadOnlyList<FoldingRange>?> first = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), Content),
			TestContext.CancellationToken
		);

		Task<IReadOnlyList<FoldingRange>?> second = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		loss.CutTheConnection();

		Assert.IsNotNull(await first.ConfigureAwait(false));
		Assert.IsNotNull(await second.ConfigureAwait(false));

		// The first release leaves the second request's lease on the record, so only the second release closes the document.
		Assert.AreSequenceEqual(
			["textDocument/didOpen", "textDocument/foldingRange", "textDocument/foldingRange", "textDocument/didClose"],
			client.GetSentMethodNames()
		);

		Assert.IsNull(provider.GetTrackedSnapshot(filePath));
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_WhenTheDocumentIsRenamedDuringTheRequest_OpensAndClosesItUnderItsNewPathOnTheNewConnection()
	{
		string oldFilePath = TestPaths.Script("before.test");
		string newFilePath = TestPaths.Script("after.test");

		using var client = new FakeStatefulLanguageServerClient();
		var loss = new ScriptedConnectionLoss(client, heldRequests: 1);

		LogOnlyTheSecondConnection(client);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_noIdleRetention);

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(oldFilePath), Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		provider.RenameDocument(TestDocumentUris.Of(oldFilePath), TestDocumentUris.Of(newFilePath), Content);
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		loss.CutTheConnection();

		Assert.IsNotNull(await request.ConfigureAwait(false));
		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/foldingRange", "textDocument/didClose"], client.GetSentMethodNames());

		// The lease follows the record, so the new connection holds the renamed document only while the request runs.
		Assert.AreEqual(FileUriConversion.FromPath(newFilePath), UriOfEvery(client, "textDocument/didOpen"));
		Assert.AreEqual(FileUriConversion.FromPath(newFilePath), UriOfEvery(client, "textDocument/didClose"));
		Assert.IsNull(provider.GetTrackedSnapshot(oldFilePath));
		Assert.IsNull(provider.GetTrackedSnapshot(newFilePath));
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task GetFoldingRangesAsync_WhenTheProviderIsDisposedWhileTheRetryRestartsTheConnection_ReturnsNullAndReplaysNothing()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient();
		var loss = new ScriptedConnectionLoss(client, heldRequests: 1);

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, s_noIdleRetention);

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		client.BlockNextEnsureStartedAsync();
		loss.CutTheConnection();

		await TestPolling
			.UntilAsync(() => client.StartCallCount == 2, TestPolling.DefaultTimeout, "The retry must reach the restart of the connection.")
			.ConfigureAwait(false);

		provider.Dispose();

		Assert.IsNull(await request.ConfigureAwait(false));

		// The disposal ends the start before it replays, so the traffic stays what the first connection received.
		Assert.AreSequenceEqual(["textDocument/didOpen", "textDocument/foldingRange"], client.GetSentMethodNames());
		Assert.AreEqual(2, client.StartCallCount);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public async Task OpenDocument_WhenARestartReplayIsPendingForARecordOnlyTheRequestHolds_RefreshesOnceAfterTheLifecycleRetryWithoutASecondOpen()
	{
		string filePath = TestPaths.Script("test.test");

		using var client = new FakeStatefulLanguageServerClient { SemanticTokenTypes = ["variable"] };
		var loss = new ScriptedConnectionLoss(client, heldRequests: 1);

		var announcedVersions = new List<long>();

		int localCommitDecisions = 0;

		// The sent log starts over when the connection that replays the document starts, which is the third start: the second one fails.
		client.BeforeReturningStartResult = () =>
		{
			if (client.StartCallCount == 3)
				client.ClearSentMessages();
		};

		var testHooks = new LanguageServerFeatureProviderTestHooks
		{
			DocumentSynchronizedObserver = document =>
			{
				lock (announcedVersions)
					announcedVersions.Add(document.Version);
			},

			// The host's open reaches its decision while the failed start's replay list is pending, so the commit is refused. The next
			// start succeeds, and the open's retry finds the replayed record.
			LocalCommitObserver = () =>
			{
				if (Interlocked.Increment(ref localCommitDecisions) == 1)
					client.StartResult = true;
			},
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			workspaceRootDirectoryPaths: [TestPaths.Root],
			client,
			options: s_noIdleRetention,
			testHooks: testHooks
		);

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(
			new FoldingRangeRequest(TestDocumentUris.Of(filePath), Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		// The connection drops while the request waits, and the next start fails, so it leaves its replay list pending.
		loss.DropTheConnection();
		client.StartResult = false;

		provider.OpenDocument(TestDocumentUris.Of(filePath), Content);

		await TestPolling
			.UntilAsync(() => client.StartCallCount == 3, TestPolling.DefaultTimeout, "The open must retry through a third start.")
			.ConfigureAwait(false);

		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/semanticTokens/full", 1, TestPolling.DefaultTimeout));

		loss.FailTheHeldRequests();

		Assert.IsNotNull(await request.ConfigureAwait(false));
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		// The replay opened the document once for the request, so the host's open sends no second didOpen and announces the replayed version.
		// The host's lease outlives the request's, so nothing closes the document.
		string[] sentMethodNames = client.GetSentMethodNames();

		Assert.AreEqual("textDocument/didOpen", sentMethodNames[0]);
		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/didOpen"));
		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/semanticTokens/full"));
		Assert.AreEqual(1, client.GetSentMethodCount("textDocument/foldingRange"));
		Assert.AreEqual(0, client.GetSentMethodCount("textDocument/didClose"));
		Assert.AreEqual(3, client.StartCallCount);
		Assert.AreEqual(1, Volatile.Read(ref localCommitDecisions));
		Assert.IsNotNull(provider.GetTrackedSnapshot(filePath));

		lock (announcedVersions)
			Assert.AreEqual(1, announcedVersions.Count);
	}

	public required TestContext TestContext { get; set; }

	/// <summary>
	/// Holds the first folding requests at the server, cuts the connection when the test says so, and fails the held
	/// requests with the loss, so each one takes its single retry on the next connection, where the server answers.
	/// </summary>
	private sealed class ScriptedConnectionLoss
	{
		private readonly FakeStatefulLanguageServerClient _client;
		private readonly int _heldRequests;

		private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _cut = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _requestCount;

		internal ScriptedConnectionLoss(FakeStatefulLanguageServerClient client, int heldRequests)
		{
			_client = client;
			_heldRequests = heldRequests;

			client.FoldingRangeHandler = AnswerAsync;
		}

		internal Task WaitUntilHeldAsync(CancellationToken cancellationToken) => _held.Task.WaitAsync(TestPolling.DefaultTimeout, cancellationToken);

		/// <summary>Drops the connection the way the client does, and then fails every held request.</summary>
		internal void CutTheConnection()
		{
			// The detach comes first, so a held request that fails finds the connection down and restarts it, never reuses it.
			DropTheConnection();
			FailTheHeldRequests();
		}

		/// <summary>
		/// Drops the connection the way the client does and leaves the held requests waiting for an answer.
		/// </summary>
		internal void DropTheConnection() => _client.TryMarkConnectionUnhealthy(_client.ConnectionGeneration);

		/// <summary>Fails every held request with the loss, so each takes its single retry.</summary>
		internal void FailTheHeldRequests() => _cut.TrySetResult();

		private async Task<JsonElement> AnswerAsync(JsonElement parameters, CancellationToken cancellationToken)
		{
			int requestNumber = Interlocked.Increment(ref _requestCount);

			if (requestNumber > _heldRequests)
				return s_foldingRanges;

			if (requestNumber == _heldRequests)
				_held.TrySetResult();

			await _cut.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

			throw new LanguageServerConnectionUnavailableException("Simulated connection loss.");
		}
	}
}
