using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Testing;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the outline of a Markdown file, which the sample builds by walking the content model of the Markdown package.
/// </summary>
[STATestClass]
public sealed class MarkdownHeadingSymbolProviderTests
{
	private static async Task<IReadOnlyList<DocumentSymbol>> OutlineOfAsync(string text, string filter = "")
	{
		IReadOnlyList<DocumentSymbol>? outline = await new MarkdownHeadingSymbolProvider().GetDocumentSymbolsAsync(
			new DocumentSymbolRequest(TestDocumentUris.Of("notes.md"), text)
		);

		return DocumentSymbolFilter.FilterByName(outline ?? throw new InvalidOperationException("The provider answered nothing."), filter);
	}

	private static string Describe(IReadOnlyList<DocumentSymbol> symbols, int depth = 0) =>
		string.Concat(symbols.Select(symbol => $"{new string(' ', depth)}{symbol.Name}\n{Describe(symbol.Children, depth + 1)}"));

	[TestMethod]
	public async Task Headings_NestBelowTheNearestHeadingOfALowerLevel()
	{
		const string text = "# One\n\ntext\n\n## One A\n\n### One A1\n\n## One B\n\n# Two\n\nSetext two\n----------\n";

		IReadOnlyList<DocumentSymbol> outline = await OutlineOfAsync(text);

		Assert.AreEqual("One\n One A\n  One A1\n One B\nTwo\n Setext two\n", Describe(outline));

		DocumentSymbol oneA = outline[0].Children[0];

		Assert.AreEqual(DocumentSymbolKind.String, oneA.Kind);
		Assert.AreEqual("## One A", oneA.SelectionRange?.GetText(text));

		// The range is the section: it runs to the next heading of the same or a higher level and holds the headings below.
		Assert.AreEqual("## One A\n\n### One A1\n\n", oneA.Range?.GetText(text));
		Assert.AreEqual("### One A1\n\n", oneA.Children[0].Range?.GetText(text));
		Assert.AreEqual("# Two\n\nSetext two\n----------\n", outline[1].Range?.GetText(text));
	}

	[TestMethod]
	public async Task ASetextHeading_IsSelectedByItsFirstLine_AndCoversBothLines()
	{
		const string text = "Title\n=====\n\ntext";

		DocumentSymbol heading = (await OutlineOfAsync(text)).Single();

		Assert.AreEqual("Title", heading.SelectionRange?.GetText(text));
		Assert.AreEqual("Title\n=====\n\ntext", heading.Range?.GetText(text));
	}

	[TestMethod]
	public async Task AHeadingThatARepeatingCodeBlockPrecedes_IsFoundAtItsOwnPlace()
	{
		const string text = "Intro\n\n```md\n# Same\n```\n\n# Same\n";

		DocumentSymbol heading = (await OutlineOfAsync(text)).Single();

		Assert.AreEqual(text.LastIndexOf("# Same", StringComparison.Ordinal), heading.Range?.Offset);
	}

	[TestMethod]
	public async Task Headings_InsideQuotesListsAndTables_AreListedToo()
	{
		const string text = "> # Quoted\n\n- # Listed\n\n| A |\n| --- |\n| b |\n\n# Last\n";

		IReadOnlyList<DocumentSymbol> outline = await OutlineOfAsync(text);

		Assert.AreEqual("Quoted\nListed\nLast\n", Describe(outline));
		Assert.AreEqual("# Listed\n\n| A |\n| --- |\n| b |\n\n", outline[1].Range?.GetText(text));
	}

	[TestMethod]
	public async Task AHeadingName_ReadsTheTextOfItsInlinesWithoutTheirMarks()
	{
		const string text = "# A **bold** `code` [link](https://example.com) ~~gone~~\n";
		Assert.AreEqual("A bold code link gone", (await OutlineOfAsync(text)).Single().Name);
	}

	[TestMethod]
	public async Task OffsetsOfACrLfText_PointIntoThatText()
	{
		const string text = "# One\r\n\r\ntext\r\n\r\n## Two\r\n";

		DocumentSymbol two = (await OutlineOfAsync(text)).Single().Children.Single();

		Assert.AreEqual("## Two\r\n", two.Range?.GetText(text));
		Assert.AreEqual("## Two", two.SelectionRange?.GetText(text));
	}

	[TestMethod]
	public async Task TheFilter_NarrowsTheOutlineByName()
	{
		const string text = "# Alpha\n\n## Beta\n\n# Gamma\n";
		Assert.AreEqual("Alpha\n Beta\n", Describe(await OutlineOfAsync(text, "bet")));
	}

	[TestMethod]
	public async Task ATextWithoutHeadings_HasAnEmptyOutline() => Assert.IsEmpty(await OutlineOfAsync("just text\n\n- a list\n"));

	[TestMethod]
	public async Task TheOutlineOfTheReadme_ListsItsHeadings_InTheTabOfTheSample()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(workbench.Files.ReadmePath);

				await readme.Session.Language.Outline.RefreshAsync();

				Assert.AreEqual("The sample folder\n What to try\n", Describe(readme.Session.Language.Outline.Symbols));
			}
		);
	}
}
