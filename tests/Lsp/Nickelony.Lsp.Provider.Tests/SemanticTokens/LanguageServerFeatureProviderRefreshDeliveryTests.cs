using System.Text.Json;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the provider takes the refresh signal when the client delivers it on the thread pool and coalesces
/// a burst.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRefreshDeliveryTests
{
	private const string Content = "local value = 1";
	private const string FullMethod = "textDocument/semanticTokens/full";

	private static readonly string[] s_filePaths = [TestPaths.Script("a.test"), TestPaths.Script("b.test"), TestPaths.Script("c.test")];

	private static JsonElement TokenAt(int offset) =>
		JsonSerializer.SerializeToElement(new { data = new[] { 0, offset, 3, 0, 0 }, resultId = $"tokens-{offset}" });

	private static async Task<(
		FakeStatefulLanguageServerClient Client,
		LanguageServerFeatureProvider Provider,
		FakeCoalescingSignalDelivery Delivery
	)> OpenDocumentsAsync()
	{
		var client = new FakeStatefulLanguageServerClient { SupportsSemanticTokensFull = true, SemanticTokenTypes = ["variable"] };
		LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client);

		foreach (string filePath in s_filePaths)
			provider.OpenDocument(TestDocumentUris.Of(filePath), Content);

		await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(s_filePaths.Length, client.GetSentMethodCount(FullMethod), "Each open document asks for its tokens once.");

		return (client, provider, client.DeliverSemanticTokensRefreshConcurrently());
	}

	private static void AssertEveryDocumentHoldsTheTokenAt(LanguageServerFeatureProvider provider, int offset)
	{
		foreach (string filePath in s_filePaths)
			Assert.AreEqual(offset, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens.Single().Range.Offset, filePath);
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_WhenTheClientCollapsesABurstIntoOneDelivery_RefreshesEveryOpenDocumentOnceWithTheLatestTokens()
	{
		(FakeStatefulLanguageServerClient client, LanguageServerFeatureProvider provider, FakeCoalescingSignalDelivery delivery) =
			await OpenDocumentsAsync().ConfigureAwait(false);

		using (client)
		{
			using (provider)
			{
				AssertEveryDocumentHoldsTheTokenAt(provider, offset: 6);

				// The server's answers have moved on by the time the burst is delivered.
				foreach (string _ in s_filePaths)
					client.EnqueueSemanticTokensFullResponse(TokenAt(9));

				delivery.HoldNextDelivery();

				Parallel.For(0, 8, _ => client.RaiseSemanticTokensRefreshRequested());

				Assert.AreEqual(8, delivery.RaiseCount);
				Assert.AreEqual(0, delivery.DeliveryCount, "The held delivery has not taken the pending request.");

				delivery.ReleaseHeldDelivery();

				await delivery.WhenIdleAsync().WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
				await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

				Assert.IsNull(delivery.Failure);
				Assert.AreEqual(1, delivery.DeliveryCount, "The eight requests collapse into one delivery.");
				Assert.AreEqual(s_filePaths.Length * 2, client.GetSentMethodCount(FullMethod), "One delivery refreshes each open document once.");

				AssertEveryDocumentHoldsTheTokenAt(provider, offset: 9);
			}
		}
	}

	[TestMethod]
	public async Task SemanticTokensRefreshRequested_WhenSeveralThreadsRaiseItAtOnce_RefreshesEveryOpenDocumentOncePerDelivery()
	{
		(FakeStatefulLanguageServerClient client, LanguageServerFeatureProvider provider, FakeCoalescingSignalDelivery delivery) =
			await OpenDocumentsAsync().ConfigureAwait(false);

		using (client)
		{
			using (provider)
			{
				Parallel.For(0, 32, _ => client.RaiseSemanticTokensRefreshRequested());

				await delivery.WhenIdleAsync().WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
				await provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

				Assert.IsNull(delivery.Failure);
				Assert.AreEqual(32, delivery.RaiseCount);
				Assert.IsInRange(1, 32, delivery.DeliveryCount);

				// A delivery stands for every request it absorbed, so the provider owes each open document one refresh per delivery, no more and no less.
				Assert.AreEqual(s_filePaths.Length * (1 + delivery.DeliveryCount), client.GetSentMethodCount(FullMethod));

				foreach (string filePath in s_filePaths)
					Assert.HasCount(1, provider.GetSemanticTokens(TestDocumentUris.Of(filePath)).Tokens);
			}
		}
	}

	public required TestContext TestContext { get; set; }
}
