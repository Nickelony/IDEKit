using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class LinkedEditingProviderTests
{
	// The name `tag` stands at characters 1 to 4 of the first line and at characters 2 to 5 of the second.
	private const string Document = "<tag>\n</tag>";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.xml"));

	private static LinkedEditingRangesResponse Response(object shape) => TestPayloads.Deserialize<LinkedEditingRangesResponse>(shape);

	private static object RangeAt(int line, int start, int end) =>
		new { start = new { line, character = start }, end = new { line, character = end } };

	private static LinkedEditingRangeRequest Request(int caretOffset = 2) => new(s_documentUri, Document, caretOffset);

	private static (RecordingDocumentRequestPipeline Pipeline, LinkedEditingProvider Provider) Create()
	{
		var pipeline = new RecordingDocumentRequestPipeline();
		return (pipeline, new LinkedEditingProvider(pipeline));
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_SendsTheCaretPositionGatedOnTheFlag()
	{
		(RecordingDocumentRequestPipeline pipeline, LinkedEditingProvider provider) = Create();

		await provider.GetLinkedEditingRangesAsync(Request(caretOffset: 8), TestContext.CancellationToken).ConfigureAwait(false);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.LinkedEditingRange, request.Method);
		Assert.AreEqual(8, request.Offset);
		Assert.IsNull(request.FallbackValue);

		System.Text.Json.JsonElement position = request.SerializeParameters().GetProperty("position");

		Assert.AreEqual(1, position.GetProperty("line").GetInt32());
		Assert.AreEqual(2, position.GetProperty("character").GetInt32());

		using var supported = new FakeLanguageServerClient { SupportsLinkedEditing = true };
		using var unsupported = new FakeLanguageServerClient { SupportsDocumentColors = true };

		Assert.IsTrue(request.SupportsRequest!(supported));
		Assert.IsFalse(request.SupportsRequest!(unsupported));
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_ReadsTheRangesAsOffsetsAndKeepsTheWordPattern()
	{
		(RecordingDocumentRequestPipeline pipeline, LinkedEditingProvider provider) = Create();

		pipeline.Response = Response(new { ranges = new[] { RangeAt(1, 2, 5), RangeAt(0, 1, 4) }, wordPattern = "[a-z]+" });

		LinkedEditingRanges? answer = await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNotNull(answer);
		Assert.AreSequenceEqual([new TextRange(8, 3), new TextRange(1, 3)], answer.Ranges);
		Assert.AreEqual("[a-z]+", answer.WordPattern);
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_TreatsABlankWordPatternAsNone()
	{
		(RecordingDocumentRequestPipeline pipeline, LinkedEditingProvider provider) = Create();

		pipeline.Response = Response(new { ranges = new[] { RangeAt(0, 1, 4), RangeAt(1, 2, 5) }, wordPattern = "  " });

		LinkedEditingRanges? answer = await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsNull(answer!.WordPattern);
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_WithoutAResponse_AnswersNull()
	{
		(_, LinkedEditingProvider provider) = Create();
		Assert.IsNull(await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_AnAnswerThatLinksNothing_AnswersNull()
	{
		(RecordingDocumentRequestPipeline pipeline, LinkedEditingProvider provider) = Create();

		pipeline.Response = Response(new { ranges = new[] { RangeAt(0, 1, 4) } });

		Assert.IsNull(
			await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false),
			"One range links nothing."
		);

		pipeline.Response = Response(new { ranges = Array.Empty<object>() });
		Assert.IsNull(await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));

		pipeline.Response = Response(new { wordPattern = "x" });
		Assert.IsNull(await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_ARangeThatCannotBePlaced_LinksNothingAtAll()
	{
		(RecordingDocumentRequestPipeline pipeline, LinkedEditingProvider provider) = Create();

		// The second range ends before it starts, so the first would be edited without its partner.
		pipeline.Response = Response(new { ranges = new object[] { RangeAt(0, 1, 4), RangeAt(1, 5, 2) } });

		Assert.IsNull(await provider.GetLinkedEditingRangesAsync(Request(), TestContext.CancellationToken).ConfigureAwait(false));
	}

	public TestContext TestContext { get; set; } = null!;
}
