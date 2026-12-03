using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;
using FeatureTriggerKind = Nickelony.CodeKit.LanguageFeatures.InlineCompletions.InlineCompletionTriggerKind;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class InlineCompletionProviderTests
{
	private const string Document = "local x = 1\nfo";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static InlineCompletionItemPayload Payload(object shape) => TestPayloads.Deserialize<InlineCompletionItemPayload>(shape);

	private static InlineCompletionRequest Request(FeatureTriggerKind kind = FeatureTriggerKind.Automatic) =>
		new(documentUri: s_documentUri, documentText: Document, caretOffset: Document.Length, triggerKind: kind);

	[TestMethod]
	public async Task GetInlineCompletionsAsync_SendsTheCaretAndTheTriggerKindGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();
		var provider = new InlineCompletionProvider(pipeline);

		await provider.GetInlineCompletionsAsync(Request(FeatureTriggerKind.Invoked), TestContext.CancellationToken).ConfigureAwait(false);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.InlineCompletion, request.Method);
		Assert.AreEqual(Document.Length, request.Offset);
		Assert.IsNull(request.FallbackValue, "A request that fails must not remove the suggestion on show.");

		System.Text.Json.JsonElement parameters = request.SerializeParameters();

		Assert.AreEqual(1, parameters.GetProperty("position").GetProperty("line").GetInt32());
		Assert.AreEqual(2, parameters.GetProperty("position").GetProperty("character").GetInt32());
		Assert.AreEqual(1, parameters.GetProperty("context").GetProperty("triggerKind").GetInt32());

		using var supported = new FakeLanguageServerClient { SupportsInlineCompletions = true };
		using var unsupported = new FakeLanguageServerClient { SupportsInlayHints = true };

		Assert.IsTrue(request.SupportsRequest!(supported));
		Assert.IsFalse(request.SupportsRequest!(unsupported));
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_AutomaticRequest_SendsTheAutomaticKind()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new InlineCompletionProvider(pipeline).GetInlineCompletionsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, pipeline.SingleRequest.SerializeParameters().GetProperty("context").GetProperty("triggerKind").GetInt32());
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_WithoutAResponse_AnswersNull()
	{
		var provider = new InlineCompletionProvider(new RecordingDocumentRequestPipeline());
		Assert.IsNull(await provider.GetInlineCompletionsAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_ReadsTheTextTheRangeAndTheSnippetFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = new InlineCompletionResponse([
				Payload(
					new
					{
						insertText = "for i = 1, 10 do end",
						range = new { start = new { line = 1, character = 0 }, end = new { line = 1, character = 2 } },
					}
				),

				Payload(new { insertText = new { kind = "snippet", value = "function ${1:name}() end" } }),
			]),
		};

		IReadOnlyList<InlineCompletionItem>? items = await new InlineCompletionProvider(pipeline)
			.GetInlineCompletionsAsync(Request(), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsNotNull(items);
		Assert.HasCount(2, items);

		Assert.AreEqual("for i = 1, 10 do end", items[0].InsertText);
		Assert.AreEqual(TextRange.FromBounds(12, 14), items[0].Range);
		Assert.IsFalse(items[0].IsSnippet);

		Assert.AreEqual("function ${1:name}() end", items[1].InsertText);
		Assert.IsNull(items[1].Range);
		Assert.IsTrue(items[1].IsSnippet);
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_LeavesOutAnItemWithoutTextAndAnItemWithAnEmptyText()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = new InlineCompletionResponse([
				Payload(new { filterText = "x" }),
				Payload(new { insertText = "" }),
				Payload(new { insertText = "ok" }),
			]),
		};

		IReadOnlyList<InlineCompletionItem>? items = await new InlineCompletionProvider(pipeline)
			.GetInlineCompletionsAsync(Request(), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual("ok", Assert.ContainsSingle(items!).InsertText);
	}

	public TestContext TestContext { get; set; } = null!;
}
