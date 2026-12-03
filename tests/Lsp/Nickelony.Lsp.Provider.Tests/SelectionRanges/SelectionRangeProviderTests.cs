using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how the selection range request is sent, gated and read back.</summary>
[TestClass]
public sealed class SelectionRangeProviderTests
{
	private const string Document = "print(add(1, two))";

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("a.lua"));

	private static RangePayload Range(int start, int end) => new(new PositionPayload(0, start), new PositionPayload(0, end));

	[TestMethod]
	public async Task GetSelectionRangesAsync_SendsTheOnePositionGatedOnTheFlag()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new SelectionRangeProvider(pipeline).GetSelectionRangesAsync(new SelectionRangeRequest(s_documentUri, Document, offset: 15));

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.SelectionRange, request.Method);
		Assert.AreEqual(new TextPosition(0, 15), request.Position);

		Assert.AreEqual(15, Assert.ContainsSingle(request.Parameters.GetProperty("positions").EnumerateArray()).GetProperty("character").GetInt32());
		Assert.IsNotNull(request.SupportsRequest);

		using var supported = new FakeLanguageServerClient { SupportsSelectionRanges = true };
		using var unsupported = new FakeLanguageServerClient { SupportsDocumentHighlights = true };

		Assert.IsTrue(request.SupportsRequest(supported));
		Assert.IsFalse(request.SupportsRequest(unsupported));
	}

	[TestMethod]
	public async Task GetSelectionRangesAsync_WithoutAResponse_AnswersNothing()
	{
		var provider = new SelectionRangeProvider(new RecordingDocumentRequestPipeline());
		Assert.IsEmpty(await provider.GetSelectionRangesAsync(new SelectionRangeRequest(s_documentUri, Document, 0)));
	}

	[TestMethod]
	public async Task GetSelectionRangesAsync_WalksTheParentsFromTheInnermostOutward()
	{
		var chain = new SelectionRangePayload(Range(14, 17), new SelectionRangePayload(Range(10, 17), new SelectionRangePayload(Range(0, 18))));

		var pipeline = new RecordingDocumentRequestPipeline { Response = (IReadOnlyList<SelectionRangePayload>)[chain] };

		IReadOnlyList<TextRange> ranges = await new SelectionRangeProvider(pipeline).GetSelectionRangesAsync(
			new SelectionRangeRequest(s_documentUri, Document, 15)
		);

		Assert.AreSequenceEqual([TextRange.FromBounds(14, 17), TextRange.FromBounds(10, 17), TextRange.FromBounds(0, 18)], [.. ranges]);
	}

	[TestMethod]
	public async Task GetSelectionRangesAsync_LeavesOutAStepThatRepeatsOrDoesNotHoldTheOneBefore_AndEndsAtAStepWithoutARange()
	{
		var chain = new SelectionRangePayload(
			Range(10, 17),

			new SelectionRangePayload(
				Range(10, 17),

				new SelectionRangePayload(
					Range(12, 15),
					new SelectionRangePayload(Range(0, 18), new SelectionRangePayload(null, new SelectionRangePayload(Range(0, 18))))
				)
			)
		);

		var pipeline = new RecordingDocumentRequestPipeline { Response = (IReadOnlyList<SelectionRangePayload>)[chain] };

		IReadOnlyList<TextRange> ranges = await new SelectionRangeProvider(pipeline).GetSelectionRangesAsync(
			new SelectionRangeRequest(s_documentUri, Document, 15)
		);

		Assert.AreSequenceEqual([TextRange.FromBounds(10, 17), TextRange.FromBounds(0, 18)], [.. ranges]);
	}

	[TestMethod]
	public void TheRequest_RejectsAnOffsetOutsideTheDocument()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new SelectionRangeRequest(s_documentUri, Document, Document.Length + 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SelectionRangeRequest(null!, Document, 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SelectionRangeRequest(s_documentUri, null!, 0));
	}
}
