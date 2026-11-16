using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a background request that outlasts the request timeout, which a slow server meets while it indexes:
/// the provider counts the timeout once and keeps the server instead of restarting it again and again.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderSlowBackgroundRequestTests
{
	private const string DiagnosticMethod = "textDocument/diagnostic";
	private const string TokensMethod = "textDocument/semanticTokens/full";

	private static readonly string s_path = TestPaths.Script("slow.test");

	private static JsonElement FullReport(string resultId)
	{
		return JsonSerializer.SerializeToElement(
			new
			{
				kind = "full",
				resultId,

				items = new[]
				{
					new
					{
						range = new { start = new { line = 0, character = 0 }, end = new { line = 0, character = 5 } },
						severity = 2,
						message = "reported",
					},
				},
			}
		);
	}

	// The fake clock moves in small steps with a real pause between them, so the work that each step releases runs before the next one.
	private async Task AdvanceAsync(FakeTimeProvider time, TimeSpan total)
	{
		for (var passed = TimeSpan.Zero; passed < total; passed += TimeSpan.FromSeconds(1))
		{
			time.Advance(TimeSpan.FromSeconds(1));
			await Task.Delay(5, TestContext.CancellationToken).ConfigureAwait(false);
		}
	}

	[TestMethod]
	public async Task APullThatOutlastsTheRequestTimeout_IsAskedOnceAndNeverRestartsTheServer()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SupportsPullDiagnostics = true };

		// The server needs longer than the default request timeout of ten seconds, and the user does nothing meanwhile.
		client.CustomRequestHandlers[DiagnosticMethod] = async (_, token) =>
		{
			await Task.Delay(TimeSpan.FromSeconds(12), time, token).ConfigureAwait(false);
			return FullReport("r1");
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, timeProvider: time);

		var failures = new List<StartupFailure>();
		provider.StartupFailed += (_, eventArgs) => failures.Add(eventArgs.Failure);

		provider.OpenDocument(TestDocumentUris.Of(s_path), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DiagnosticMethod, 1, TestPolling.DefaultTimeout));

		await AdvanceAsync(time, TimeSpan.FromMinutes(2)).ConfigureAwait(false);

		Assert.AreEqual(1, client.GetSentMethodCount(DiagnosticMethod), "A pull that timed out is not asked again.");
		Assert.AreEqual(1, client.StartCallCount);
		Assert.AreEqual(0, client.MarkConnectionUnhealthyCallCount);
		Assert.AreEqual(LanguageServerFeatureProviderState.Ready, provider.State);
		Assert.IsEmpty(failures);
	}

	[TestMethod]
	public async Task APullThatAnswersBeforeTheRequestTimeout_ShowsItsDiagnostics()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SupportsPullDiagnostics = true };

		client.CustomRequestHandlers[DiagnosticMethod] = async (_, token) =>
		{
			await Task.Delay(TimeSpan.FromSeconds(8), time, token).ConfigureAwait(false);
			return FullReport("r1");
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, timeProvider: time);

		DocumentUri uri = TestDocumentUris.Of(s_path);

		provider.OpenDocument(uri, "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync(DiagnosticMethod, 1, TestPolling.DefaultTimeout));

		await AdvanceAsync(time, TimeSpan.FromSeconds(9)).ConfigureAwait(false);

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => provider.GetDiagnostics(uri).Diagnostics.Count == 1, TestPolling.DefaultTimeout));
		Assert.AreEqual(1, client.StartCallCount);
	}

	[TestMethod]
	public async Task ASemanticTokensRefreshThatOutlastsTheRequestTimeout_IsAskedOnceAndNeverRestartsTheServer()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SemanticTokenTypes = ["variable"] };

		// The gate is never released, so the request runs into the timeout.
		client.BlockNextSemanticTokensFullRequest();

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, timeProvider: time);

		provider.OpenDocument(TestDocumentUris.Of(s_path), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync(TokensMethod, 1, TestPolling.DefaultTimeout));

		await AdvanceAsync(time, TimeSpan.FromMinutes(2)).ConfigureAwait(false);

		Assert.AreEqual(1, client.GetSentMethodCount(TokensMethod));
		Assert.AreEqual(1, client.StartCallCount);
		Assert.AreEqual(0, client.MarkConnectionUnhealthyCallCount);
	}

	[TestMethod]
	public async Task ASemanticTokensAnswerOfNull_IsFinalAndNotAskedAgain()
	{
		var time = new FakeTimeProvider();
		using var client = new FakeStatefulLanguageServerClient { SemanticTokenTypes = ["variable"] };

		for (int i = 0; i < 8; i++)
			client.EnqueueSemanticTokensFullResponse(JsonSerializer.SerializeToElement<object?>(null));

		using LanguageServerFeatureProvider provider = TestProviders.Create([TestPaths.Root], client, timeProvider: time);

		provider.OpenDocument(TestDocumentUris.Of(s_path), "local value = 1");

		Assert.IsTrue(await client.WaitForMethodCountAsync(TokensMethod, 1, TestPolling.DefaultTimeout));

		await AdvanceAsync(time, TimeSpan.FromSeconds(5)).ConfigureAwait(false);

		Assert.AreEqual(1, client.GetSentMethodCount(TokensMethod), "A null answer is a complete answer.");
	}

	[TestMethod]
	public async Task ARequestThatTimesOutOnTheForegroundPath_StillCountsTowardTheRestart()
	{
		using var client = new FakeStatefulLanguageServerClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create(
			[TestPaths.Root],
			client,
			options: new LanguageServerFeatureProviderOptions { RequestTimeout = TimeSpan.FromMilliseconds(100), RequestTimeoutRestartThreshold = 1 }
		);

		client.TimedOutHoverRequestsRemaining = 1;

		HoverInformation? hover = await provider
			.GetHoverAsync(filePath: s_path, documentText: "local value = 1", position: new TextPosition(0, 0), cancellationToken: TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsNull(hover);
		Assert.AreEqual(1, client.MarkConnectionUnhealthyCallCount);
	}

	public required TestContext TestContext { get; set; }
}
