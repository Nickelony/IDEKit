using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a request whose document only the request's temporary lease holds when the connection changes under it: the restart reopens the
/// document on the new connection before the request retries, and the lease release still closes it exactly once.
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

	private static string UriOfEvery(FakeStatefulLanguageServerClient client, string method) =>
		string.Join(',', client.GetNotificationParameters(method).Select(static parameters => parameters.GetProperty("textDocument").GetProperty("uri").GetString()));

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

		provider.OpenDocument(filePath, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(new FoldingRangeRequest(filePath, Content), TestContext.CancellationToken);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		// The close drops the host's lease while the request still holds its own, so the close waits for the request's release.
		provider.CloseDocument(filePath);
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

		Task<IReadOnlyList<FoldingRange>?> first = provider.GetFoldingRangesAsync(new FoldingRangeRequest(filePath, Content), TestContext.CancellationToken);
		Task<IReadOnlyList<FoldingRange>?> second = provider.GetFoldingRangesAsync(new FoldingRangeRequest(filePath, Content), TestContext.CancellationToken);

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
			new FoldingRangeRequest(oldFilePath, Content),
			TestContext.CancellationToken
		);

		await loss.WaitUntilHeldAsync(TestContext.CancellationToken).ConfigureAwait(false);

		provider.RenameDocument(oldFilePath, newFilePath, Content);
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

		Task<IReadOnlyList<FoldingRange>?> request = provider.GetFoldingRangesAsync(new FoldingRangeRequest(filePath, Content), TestContext.CancellationToken);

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

	public required TestContext TestContext { get; set; }

	/// <summary>
	/// Holds the first folding requests at the server, cuts the connection when the test says so, and fails the held requests with the loss, so each one
	/// takes its single retry on the next connection, where the server answers.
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
			_client.TryMarkConnectionUnhealthy(_client.ConnectionGeneration);
			_cut.TrySetResult();
		}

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
