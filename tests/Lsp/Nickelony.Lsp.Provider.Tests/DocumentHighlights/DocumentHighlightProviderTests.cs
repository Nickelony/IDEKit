using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how the document highlight request is sent, gated and read back.</summary>
[TestClass]
public sealed class DocumentHighlightProviderTests
{
	private const string Document = "local count = 1\ncount = count + 1";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static DocumentHighlightPayload Payload(int line, int start, int end, int? kind) =>
		new(new RangePayload(new PositionPayload(line, start), new PositionPayload(line, end)), kind);

	[TestMethod]
	public async Task GetDocumentHighlightsAsync_SendsThePositionOfTheCaretGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new DocumentHighlightProvider(pipeline).GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(s_documentUri, Document, caretOffset: 22)
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.DocumentHighlight, request.Method);
		Assert.AreEqual(new TextPosition(1, 6), request.Position);
		Assert.AreEqual(1, request.Parameters.GetProperty("position").GetProperty("line").GetInt32());
		Assert.IsNotNull(request.SupportsRequest);

		using var supported = new FakeLanguageServerClient { SupportsDocumentHighlights = true };
		using var unsupported = new FakeLanguageServerClient { SupportsReferences = true };

		Assert.IsTrue(request.SupportsRequest(supported));
		Assert.IsFalse(request.SupportsRequest(unsupported));
	}

	[TestMethod]
	public async Task GetDocumentHighlightsAsync_WithoutAResponse_AnswersNothing()
	{
		var provider = new DocumentHighlightProvider(new RecordingDocumentRequestPipeline());
		Assert.IsEmpty(await provider.GetDocumentHighlightsAsync(new DocumentHighlightRequest(s_documentUri, Document, 0)));
	}

	[TestMethod]
	public async Task GetDocumentHighlightsAsync_ReadsTheRangesAsOffsetsAndTheKindsOfTheProtocol()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response =
				(IReadOnlyList<DocumentHighlightPayload>)
					[
						Payload(line: 0, start: 6, end: 11, kind: 3),
						Payload(line: 1, start: 0, end: 5, kind: 2),
						Payload(line: 1, start: 8, end: 13, kind: 1),
						Payload(line: 1, start: 14, end: 15, kind: null),
					],
		};

		IReadOnlyList<DocumentHighlight> highlights = await new DocumentHighlightProvider(pipeline).GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(s_documentUri, Document, 8)
		);

		Assert.AreSequenceEqual(
			[
				new DocumentHighlight(TextRange.FromBounds(6, 11), DocumentHighlightKind.Write),
				new DocumentHighlight(TextRange.FromBounds(16, 21), DocumentHighlightKind.Read),
				new DocumentHighlight(TextRange.FromBounds(24, 29), DocumentHighlightKind.Text),
				new DocumentHighlight(TextRange.FromBounds(30, 31), DocumentHighlightKind.Text),
			],

			[.. highlights]
		);
	}

	[TestMethod]
	public async Task GetDocumentHighlightsAsync_LeavesOutAnOccurrenceWithoutAUsableRange()
	{
		var reversed = new DocumentHighlightPayload(new RangePayload(new PositionPayload(1, 5), new PositionPayload(1, 2)), 2);

		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response =
				(IReadOnlyList<DocumentHighlightPayload>)
					[new DocumentHighlightPayload(null, 2), reversed, Payload(line: 0, start: 6, end: 11, kind: 2)],
		};

		IReadOnlyList<DocumentHighlight> highlights = await new DocumentHighlightProvider(pipeline).GetDocumentHighlightsAsync(
			new DocumentHighlightRequest(s_documentUri, Document, 8)
		);

		Assert.AreEqual(TextRange.FromBounds(6, 11), Assert.ContainsSingle(highlights).Range);
	}

	[TestMethod]
	public void TheRequest_RejectsACaretOutsideTheDocument()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new DocumentHighlightRequest(s_documentUri, Document, Document.Length + 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentHighlightRequest(null!, Document, 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentHighlightRequest(s_documentUri, null!, 0));
	}
}
