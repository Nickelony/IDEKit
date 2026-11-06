using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class FoldingRangeResponseParserTests
{
	[TestMethod]
	public void Parse_ANullOrEmptyResponse_YieldsNoRanges()
	{
		Assert.IsEmpty(FoldingRangeResponseParser.Parse(null));
		Assert.IsEmpty(FoldingRangeResponseParser.Parse([]));
	}

	[TestMethod]
	public void Parse_KeepsTheLinesTheKindAndTheCollapsedTextInResponseOrder()
	{
		IReadOnlyList<FoldingRange> ranges = FoldingRangeResponseParser.Parse([
			new FoldingRangePayload
			{
				StartLine = 8,
				EndLine = 12,
				Kind = "comment",
			},

			new FoldingRangePayload
			{
				StartLine = 1,
				EndLine = 4,
				CollapsedText = "...",
			},
		]);

		Assert.AreSequenceEqual(
			[new FoldingRange(8, 12) { Kind = FoldingRangeKind.Comment }, new FoldingRange(1, 4) { CollapsedText = "..." }],
			[.. ranges]
		);
	}

	[TestMethod]
	public void Parse_IgnoresTheCharacterMembers()
	{
		IReadOnlyList<FoldingRange> ranges = FoldingRangeResponseParser.Parse([
			new FoldingRangePayload
			{
				StartLine = 2,
				StartCharacter = 7,
				EndLine = 5,
				EndCharacter = 1,
			},
		]);

		Assert.AreEqual(new FoldingRange(2, 5), Assert.ContainsSingle(ranges));
	}

	[TestMethod]
	public void Parse_DropsARangeWithAMissingNegativeOrReversedLine_AndKeepsTheOthers()
	{
		IReadOnlyList<FoldingRange> ranges = FoldingRangeResponseParser.Parse([
			new FoldingRangePayload { StartLine = 1 },
			new FoldingRangePayload { EndLine = 3 },
			new FoldingRangePayload { StartLine = -1, EndLine = 3 },
			new FoldingRangePayload { StartLine = 6, EndLine = 5 },
			new FoldingRangePayload { StartLine = 2, EndLine = 3 },
		]);

		Assert.AreEqual(new FoldingRange(2, 3), Assert.ContainsSingle(ranges));
	}

	[TestMethod]
	public void Parse_ARangeOfOneLine_IsKeptForTheEditorToDrop()
	{
		IReadOnlyList<FoldingRange> ranges = FoldingRangeResponseParser.Parse([new FoldingRangePayload { StartLine = 4, EndLine = 4 }]);
		Assert.AreEqual(new FoldingRange(4, 4), Assert.ContainsSingle(ranges));
	}
}
