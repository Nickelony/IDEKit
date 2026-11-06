using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class FoldingRangeProviderTests
{
	private const string Document = "function f()\n  return 1\nend";

	[TestMethod]
	public async Task GetFoldingRangesAsync_SendsADocumentScopedRequest()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FoldingRangeProvider(pipeline).GetFoldingRangesAsync(
			new FoldingRangeRequest(TestPaths.Script("a.lua"), Document),
			CancellationToken.None
		);

		RecordingDocumentRequestPipeline.RecordedRequest request = pipeline.SingleRequest;

		Assert.AreEqual(LspMethodNames.FoldingRange, request.Method);
		Assert.AreEqual(Document, request.DocumentText);
		Assert.IsNull(request.Offset);

		Assert.AreEqual(
			RecordingDocumentRequestPipeline.RecordedRequest.Uri,
			request.Parameters.GetProperty("textDocument").GetProperty("uri").GetString()
		);
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_GatesTheRequestOnTheFoldingRangeCapability()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		await new FoldingRangeProvider(pipeline).GetFoldingRangesAsync(
			new FoldingRangeRequest(TestPaths.Script("a.lua"), Document),
			CancellationToken.None
		);

		Func<ILanguageServerClient, bool>? gate = pipeline.SingleRequest.SupportsRequest;

		Assert.IsNotNull(gate);

		using var unsupported = new FakeLanguageServerClient { SupportsFoldingRange = false };
		using var supported = new FakeLanguageServerClient { SupportsFoldingRange = true };

		Assert.IsFalse(gate(unsupported));
		Assert.IsTrue(gate(supported));
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_WithoutAResponse_ReturnsAnEmptyList()
	{
		var pipeline = new RecordingDocumentRequestPipeline();

		IReadOnlyList<FoldingRange> ranges = await new FoldingRangeProvider(pipeline).GetFoldingRangesAsync(
			new FoldingRangeRequest(TestPaths.Script("a.lua"), Document),
			CancellationToken.None
		);

		Assert.IsEmpty(ranges);
	}

	[TestMethod]
	public async Task GetFoldingRangesAsync_MapsTheResponseOntoTheSharedModel()
	{
		var pipeline = new RecordingDocumentRequestPipeline
		{
			Response = TestPayloads.Deserialize<FoldingRangePayload[]>(
				new object[]
				{
					new
					{
						startLine = 0,
						endLine = 2,
						kind = "region",
						collapsedText = "f...",
					},

					new { startLine = 1, endLine = 1 },
				}
			),
		};

		IReadOnlyList<FoldingRange> ranges = await new FoldingRangeProvider(pipeline).GetFoldingRangesAsync(
			new FoldingRangeRequest(TestPaths.Script("a.lua"), Document),
			CancellationToken.None
		);

		Assert.AreSequenceEqual(
			[new FoldingRange(0, 2) { Kind = FoldingRangeKind.Region, CollapsedText = "f..." }, new FoldingRange(1, 1)],
			[.. ranges]
		);
	}
}
