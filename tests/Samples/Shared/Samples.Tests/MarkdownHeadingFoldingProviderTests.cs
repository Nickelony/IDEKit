using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Testing;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the folds of a Markdown file, which the sample serves from its headings without a language server.
/// </summary>
[STATestClass]
public sealed class MarkdownHeadingFoldingProviderTests
{
	private static async Task<IReadOnlyList<FoldingRange>> FoldsOfAsync(string text)
	{
		var provider = new MarkdownHeadingFoldingProvider();
		IReadOnlyList<FoldingRange>? folds = await provider.GetFoldingRangesAsync(new FoldingRangeRequest(TestDocumentUris.Of("notes.md"), text));

		Assert.IsNotNull(folds);
		return folds;
	}

	[TestMethod]
	public async Task ASection_RunsToTheLineBeforeTheNextHeadingOfTheSameOrAHigherLevel_WithoutItsBlankLines()
	{
		const string text = "# One\n\ntext\n\n## One A\n\ntext\n\n# Two\n\ntail\n";

		IReadOnlyList<FoldingRange> folds = await FoldsOfAsync(text);

		Assert.AreSequenceEqual(
			[
				new FoldingRange(0, 6) { Kind = FoldingRangeKind.Region },
				new FoldingRange(4, 6) { Kind = FoldingRangeKind.Region },
				new FoldingRange(8, 10) { Kind = FoldingRangeKind.Region },
			],

			[.. folds]
		);
	}

	[TestMethod]
	public async Task AHeadingWithNothingBelowIt_FoldsNothing()
	{
		IReadOnlyList<FoldingRange> folds = await FoldsOfAsync("# A\n# B\ntext");
		Assert.AreEqual(new FoldingRange(1, 2) { Kind = FoldingRangeKind.Region }, Assert.ContainsSingle(folds));
	}

	[TestMethod]
	public async Task ASetextHeading_FoldsFromItsUnderline_SoBothLinesOfTheHeadingStayVisible()
	{
		IReadOnlyList<FoldingRange> folds = await FoldsOfAsync("Title\n=====\n\ntext");

		Assert.AreEqual(1, Assert.ContainsSingle(folds).StartLine);
		Assert.AreEqual(3, folds[0].EndLine);
	}

	[TestMethod]
	public async Task ATextWithCrLfTerminators_FoldsTheSameLines()
	{
		IReadOnlyList<FoldingRange> folds = await FoldsOfAsync("# One\r\n\r\ntext\r\n");
		Assert.AreEqual(new FoldingRange(0, 2) { Kind = FoldingRangeKind.Region }, Assert.ContainsSingle(folds));
	}

	[TestMethod]
	public async Task ATextWithoutHeadings_FoldsNothing()
	{
		Assert.IsEmpty(await FoldsOfAsync("just text\n\nmore text"));
		Assert.IsEmpty(await FoldsOfAsync(string.Empty));
	}
}
