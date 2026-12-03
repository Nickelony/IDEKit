using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers a document that two language servers serve at once, each behind a real provider over a fake client.
/// </summary>
[TestClass]
public sealed class CompositeLanguageServerFeatureProviderScenarioTests
{
	private const string Content = "local value = 1\n";

	private static readonly string s_workspaceRoot = TestPaths.Root;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ADocumentServedByTwoServers_ShowsTheDiagnosticsAndTheCompletionsOfBoth()
	{
		string path = TestPaths.Script("test.test");
		DocumentUri document = TestDocumentUris.Of(path);

		using var firstClient = new FakeStatefulLanguageServerClient { SupportsCompletion = true, CompletionResponse = Items("alpha") };
		using var secondClient = new FakeStatefulLanguageServerClient { SupportsCompletion = true, CompletionResponse = Items("beta") };

		using var composite = new CompositeLanguageServerFeatureProvider([
			TestProviders.Create([s_workspaceRoot], firstClient),
			TestProviders.Create([s_workspaceRoot], secondClient),
		]);

		var updates = new List<DiagnosticsChangedEventArgs>();

		composite.DiagnosticsChanged += (_, eventArgs) =>
		{
			lock (updates)
				updates.Add(eventArgs);
		};

		composite.OpenDocument(document, Content);

		Assert.IsTrue(await firstClient.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await secondClient.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));

		firstClient.PublishDiagnostics(Published(path, "From the first server."));
		secondClient.PublishDiagnostics(Published(path, "From the second server."));

		Assert.AreSequenceEqual(
			["From the first server.", "From the second server."],
			composite.GetDiagnostics(document).Diagnostics.Select(diagnostic => diagnostic.Message)
		);

		await TestPolling.UntilAsync(
			() => LastUpdateMessages(updates).Length == 2,
			TestPolling.DefaultTimeout,
			"The composite never announced the diagnostics of both servers."
		);

		Assert.AreSequenceEqual(["From the first server.", "From the second server."], LastUpdateMessages(updates));

		IReadOnlyList<CompletionItem> items = await composite.GetCompletionItemsAsync(
			new CompletionRequest(document, Content, 5),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["alpha", "beta"], items.Select(item => item.Label));
		Assert.AreEqual(1, firstClient.GetSentMethodCount("textDocument/completion"));
		Assert.AreEqual(1, secondClient.GetSentMethodCount("textDocument/completion"));
	}

	[TestMethod]
	public async Task AServerThatLeavesAFeatureUnanswered_HidesNothingOfTheOther()
	{
		string path = TestPaths.Script("test.test");
		DocumentUri document = TestDocumentUris.Of(path);

		// The first server offers no completion, answers no hover and publishes nothing; the second does each.
		using var silentClient = new FakeStatefulLanguageServerClient { SupportsCompletion = false, SupportsHover = true };

		using var answeringClient = new FakeStatefulLanguageServerClient
		{
			SupportsCompletion = true,
			CompletionResponse = Items("beta"),
			HoverResponse = JsonSerializer.SerializeToElement(new { contents = new { kind = "plaintext", value = "From the second server." } }),
		};

		using LanguageServerFeatureProvider silent = TestProviders.Create([s_workspaceRoot], silentClient);
		using LanguageServerFeatureProvider answering = TestProviders.Create([s_workspaceRoot], answeringClient);

		using var composite = new CompositeLanguageServerFeatureProvider([silent, answering]);

		composite.OpenDocument(document, Content);

		Assert.IsTrue(await silentClient.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await answeringClient.WaitForMethodCountAsync("textDocument/didOpen", 1, TestPolling.DefaultTimeout));
		Assert.IsTrue(await TestPolling.ForConditionAsync(() => silent.IsAvailable && answering.IsAvailable, TestPolling.DefaultTimeout));

		answeringClient.PublishDiagnostics(Published(path, "From the second server."));

		IReadOnlyList<CompletionItem> items = await composite.GetCompletionItemsAsync(
			new CompletionRequest(document, Content, 5),
			TestContext.CancellationToken
		);

		HoverInformation? hover = await composite.GetHoverAsync(new HoverRequest(document, Content, 3), TestContext.CancellationToken);

		Assert.AreEqual("beta", Assert.ContainsSingle(items).Label);
		Assert.AreEqual("From the second server.", hover?.Content.Value);
		Assert.AreEqual("From the second server.", Assert.ContainsSingle(composite.GetDiagnostics(document).Diagnostics).Message);
		Assert.AreEqual(0, silentClient.GetSentMethodCount("textDocument/completion"));
	}

	private static JsonElement Items(params string[] labels)
	{
		return JsonSerializer.SerializeToElement(
			new
			{
				items = labels
					.Select(label => new
					{
						label,
						kind = 3,
						insertText = label,
					})
					.ToArray(),
			}
		);
	}

	private static PublishDiagnosticsParams Published(string path, string message)
	{
		return new PublishDiagnosticsParams(
			new Uri(path).AbsoluteUri,
			1,

			[
				new DiagnosticPayload(
					Range: new RangePayload(new PositionPayload(0, 6), new PositionPayload(0, 11)),
					Severity: Protocol.DiagnosticSeverity.Warning,
					message,
					Source: null,
					Code: null
				),
			]
		);
	}

	private static string[] LastUpdateMessages(List<DiagnosticsChangedEventArgs> updates)
	{
		lock (updates)
			return updates.Count == 0 ? [] : [.. updates[^1].Diagnostics.Select(diagnostic => diagnostic.Message)];
	}
}
