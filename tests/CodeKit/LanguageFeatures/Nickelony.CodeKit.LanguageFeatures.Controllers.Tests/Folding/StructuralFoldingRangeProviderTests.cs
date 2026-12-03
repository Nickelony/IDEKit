using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Languages;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies the folds that the provider finds by markers, brackets and indentation.</summary>
[TestClass]
public sealed partial class StructuralFoldingRangeProviderTests
{
	private static async Task<(int Start, int End)[]> FoldsAsync(string text, StructuralFoldingOptions? options = null)
	{
		var provider = new StructuralFoldingRangeProvider(options);
		IReadOnlyList<FoldingRange> ranges = (await provider.GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.NonFile, text)))!;

		return [.. ranges.OrderBy(range => range.StartLine).Select(range => (range.StartLine, range.EndLine))];
	}

	[TestMethod]
	public async Task AnIndentedBlock_FoldsUpToItsLastLineAndLeavesTheCloserVisible()
	{
		const string text = "function f()\n  if x then\n    y()\n  end\nend\n";
		Assert.AreSequenceEqual([(0, 3), (1, 2)], await FoldsAsync(text));
	}

	[TestMethod]
	public async Task TheBlankLinesAtTheEndOfABlock_StayVisibleUnlessTheFoldIncludesThem()
	{
		const string text = "if x:\n  a\n\n\nb\n";

		Assert.AreSequenceEqual([(0, 1)], await FoldsAsync(text));
		Assert.AreSequenceEqual([(0, 3)], await FoldsAsync(text, new StructuralFoldingOptions { IncludeTrailingBlankLines = true }));
	}

	[TestMethod]
	public async Task ABlankLineInsideABlock_DoesNotEndIt() => Assert.AreSequenceEqual([(0, 4)], await FoldsAsync("if x:\n  a\n\n  b\n  c\nd\n"));

	[TestMethod]
	public async Task ABlockThatEndsWithTheText_FoldsToTheLastLine() => Assert.AreSequenceEqual([(0, 2)], await FoldsAsync("head\n  one\n  two"));

	[TestMethod]
	public async Task ATabCounts_UpToTheNextTabStop()
	{
		const string text = "a\n\tb\n    c\nd\n";

		// With a tab of four columns, b and c sit at one level; with two, c is deeper than b.
		Assert.AreSequenceEqual([(0, 2)], await FoldsAsync(text, new StructuralFoldingOptions { TabSize = 4 }));
		Assert.AreSequenceEqual([(0, 2), (1, 2)], await FoldsAsync(text, new StructuralFoldingOptions { TabSize = 2 }));
	}

	[TestMethod]
	public async Task ABlockOfOneLine_FoldsThatLine() => Assert.AreSequenceEqual([(0, 1)], await FoldsAsync("a\n  b\nc\n"));

	[TestMethod]
	public async Task WithIndentationOff_NoIndentedBlockFolds() =>
		Assert.IsEmpty(await FoldsAsync("a\n  b\n  c\nd\n", new StructuralFoldingOptions { FoldByIndentation = false }));

	[TestMethod]
	public async Task AnEmptyText_FoldsNothing()
	{
		Assert.IsEmpty(await FoldsAsync(string.Empty));
		Assert.IsEmpty(await FoldsAsync("   \n\n  \n"));
	}

	[TestMethod]
	public async Task ABracketPair_FoldsTheLinesBetweenItsBrackets()
	{
		const string text = "local t = {\n  1,\n  2,\n}\n";

		Assert.AreSequenceEqual(
			[(0, 2)],
			await FoldsAsync(text, new StructuralFoldingOptions { FoldByIndentation = false, BracketPairs = BracketOperations.StandardPairs })
		);
	}

	[TestMethod]
	public async Task ACloserThatSharesItsLineWithText_IsFoldedToo()
	{
		const string text = "call(\n  a,\n  b)\n";

		Assert.AreSequenceEqual(
			[(0, 2)],
			await FoldsAsync(text, new StructuralFoldingOptions { FoldByIndentation = false, BracketPairs = BracketOperations.StandardPairs })
		);
	}

	[TestMethod]
	public async Task NestedBracketPairs_FoldOnTheirOwn()
	{
		const string text = "{\n  \"a\": [\n    1,\n    2\n  ],\n  \"b\": {\n    \"c\": 1\n  }\n}\n";

		Assert.AreSequenceEqual(
			[(0, 7), (1, 3), (5, 6)],
			await FoldsAsync(text, new StructuralFoldingOptions { FoldByIndentation = false, BracketPairs = BracketOperations.StandardPairs })
		);
	}

	[TestMethod]
	public async Task ABracketInAStringOrAComment_FoldsNothing()
	{
		const string text = "x = \"{\"\n-- (\ny = 1\n";
		var comments = new CommentSyntax("--", null, StringLiteralStyles.DoubleQuoted);

		Assert.IsEmpty(
			await FoldsAsync(
				text,

				new StructuralFoldingOptions
				{
					FoldByIndentation = false,
					BracketPairs = BracketOperations.StandardPairs,
					Comments = comments,
				}
			)
		);
	}

	[TestMethod]
	public async Task AnUnmatchedBracket_FoldsNothing()
	{
		Assert.IsEmpty(
			await FoldsAsync("{\n  a\n  b\n", new StructuralFoldingOptions { FoldByIndentation = false, BracketPairs = BracketOperations.StandardPairs })
		);
	}

	[TestMethod]
	public async Task TheRegionMarkers_FoldARegionIncludingItsEndMarker()
	{
		const string text = "-- region a\nx\ny\n-- endregion\nz\n";

		var options = new StructuralFoldingOptions
		{
			FoldByIndentation = false,
			MarkerStart = LuaRegionStart(),
			MarkerEnd = LuaRegionEnd(),
		};

		var provider = new StructuralFoldingRangeProvider(options);

		FoldingRange range = Assert.ContainsSingle((await provider.GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.NonFile, text)))!);

		Assert.AreEqual((0, 3), (range.StartLine, range.EndLine));
		Assert.AreEqual(FoldingRangeKind.Region, range.Kind);
	}

	[TestMethod]
	public async Task NestedRegions_FoldInPairs()
	{
		const string text = "#region a\n#region b\nx\n#endregion\ny\n#endregion\n";

		var options = new StructuralFoldingOptions
		{
			FoldByIndentation = false,
			MarkerStart = RegionStart(),
			MarkerEnd = RegionEnd(),
		};

		Assert.AreSequenceEqual([(0, 5), (1, 3)], await FoldsAsync(text, options));
	}

	[TestMethod]
	public async Task AnEndMarkerWithNoStart_AndAStartWithNoEnd_FoldNothing()
	{
		var options = new StructuralFoldingOptions
		{
			FoldByIndentation = false,
			MarkerStart = RegionStart(),
			MarkerEnd = RegionEnd(),
		};

		Assert.IsEmpty(await FoldsAsync("#endregion\nx\n", options));
		Assert.IsEmpty(await FoldsAsync("#region\nx\ny\n", options));
	}

	[TestMethod]
	public async Task AMarkerOptionWithNoEndPattern_FoldsNoRegion()
	{
		Assert.IsEmpty(
			await FoldsAsync(
				"#region\nx\n#endregion\n",
				new StructuralFoldingOptions { FoldByIndentation = false, MarkerStart = PreprocessorRegionStart() }
			)
		);
	}

	[TestMethod]
	public async Task ALineThatStartsAFoldOfAnEarlierSource_StartsNoneOfALaterOne()
	{
		const string text = "#region r\nfoo(\n  1,\n  2)\n#endregion\n";

		var options = new StructuralFoldingOptions
		{
			MarkerStart = PreprocessorRegionStart(),
			MarkerEnd = PreprocessorRegionEnd(),
			BracketPairs = BracketOperations.StandardPairs,
		};

		var provider = new StructuralFoldingRangeProvider(options);
		IReadOnlyList<FoldingRange> ranges = (await provider.GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.NonFile, text)))!;

		// The marker fold, the bracket fold of the call and the indentation fold of the region: each start line once.
		Assert.AreSequenceEqual([0, 1], [.. ranges.Select(range => range.StartLine).Order()]);
		Assert.AreEqual(FoldingRangeKind.Region, ranges.Single(range => range.StartLine == 0).Kind);
	}

	[TestMethod]
	public async Task AMarkerPatternThatRunsPastItsTimeout_FoldsNothingFromMarkers()
	{
		var slow = new Regex("^(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(20));
		string text = new string('a', 60) + "!\nx\n";

		Assert.IsEmpty(
			await FoldsAsync(
				text,

				new StructuralFoldingOptions
				{
					FoldByIndentation = false,
					MarkerStart = slow,
					MarkerEnd = slow,
				}
			)
		);
	}

	[TestMethod]
	public async Task AConfiguration_GivesTheOptionsThatFoldItsLanguage()
	{
		const string json = """
			{
				"comments": { "lineComment": "--" },
				"brackets": [ ["{", "}"] ],
				"folding": { "markers": { "start": "^--\\s*region", "end": "^--\\s*endregion" }, "offSide": true }
			}
			""";

		StructuralFoldingOptions options = LanguageConfigurationParser.Parse(json).CreateFoldingOptions(tabSize: 2);

		Assert.AreEqual(2, options.TabSize);
		Assert.IsTrue(options.IncludeTrailingBlankLines);
		Assert.AreEqual("--", options.Comments.LineCommentDelimiter);

		Assert.AreSequenceEqual([BracketPair.Braces], [.. options.BracketPairs]);

		Assert.IsTrue(options.MarkerStart!.IsMatch("-- region x"));
		Assert.IsTrue(options.MarkerEnd!.IsMatch("-- endregion"));
		Assert.IsNull(LanguageConfiguration.Default.CreateFoldingOptions().MarkerStart);
		Assert.IsFalse(LanguageConfiguration.Default.CreateFoldingOptions().IncludeTrailingBlankLines);
	}

	[TestMethod]
	public void TheOptions_CheckTheirArguments()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new StructuralFoldingOptions { TabSize = 0 });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new StructuralFoldingOptions { BracketPairs = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageConfigurationFoldingExtensions.CreateFoldingOptions(null!));
	}

	[TestMethod]
	public async Task ANullRequest_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new StructuralFoldingRangeProvider().GetFoldingRangesAsync(null!));

	[TestMethod]
	public async Task ACanceledToken_Cancels()
	{
		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		string text = "a\n  b\n";

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			new StructuralFoldingRangeProvider().GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.NonFile, text), source.Token)
		);
	}

	[GeneratedRegex(@"^--\s*region\b")]
	private static partial Regex LuaRegionStart();

	[GeneratedRegex(@"^--\s*endregion\b")]
	private static partial Regex LuaRegionEnd();

	[GeneratedRegex(@"^#region")]
	private static partial Regex RegionStart();

	[GeneratedRegex(@"^#endregion")]
	private static partial Regex RegionEnd();

	[GeneratedRegex("^#region")]
	private static partial Regex PreprocessorRegionStart();

	[GeneratedRegex("^#endregion")]
	private static partial Regex PreprocessorRegionEnd();
}
