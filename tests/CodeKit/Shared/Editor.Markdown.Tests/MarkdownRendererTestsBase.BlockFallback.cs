#if AVALONIA
using Microsoft.Extensions.Logging;
using SharedControl = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using Microsoft.Extensions.Logging;
using SharedControl = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

public abstract partial class MarkdownRendererTestsBase
{
	private const string SurroundedCodeBlock = "before\n\n```lua\nx = 1\n```\n\nafter";

	private static readonly CodeBlockHighlightingInstaller s_throwingInstaller = (_, _) =>
		throw new InvalidOperationException("highlighting failure");

	/// <summary>Returns the text of every paragraph in the content, in document order, without list markers.</summary>
	protected abstract IReadOnlyList<string> GetParagraphTexts(SharedControl content);

	/// <summary>
	/// Renders the Markdown with <c>CreateContentTree</c> and returns the text of every paragraph, in document order,
	/// without list markers.
	/// </summary>
	protected abstract IReadOnlyList<string> GetTreeParagraphTexts(
		string markdown,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? installer
	);

	[TestMethod]
	public void CreateContent_BlockFails_KeepsTheBlocksAroundItAndShowsItsSourceAsText()
	{
		var logger = new RecordingLogger();

		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: SurroundedCodeBlock,
			theme: null,
			options: new MarkdownRenderOptions { Logger = logger },
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreSequenceEqual(["before", "```lua\nx = 1\n```", "after"], [.. GetParagraphTexts(content)]);
		Assert.AreEqual(3, CountTopLevelBlocks(content));

		AssertOnlyTheBlockFailureWasReported(logger);
	}

	[TestMethod]
	public void CreateContentTree_BlockFails_KeepsTheBlocksAroundItAndShowsItsSourceAsText()
	{
		var logger = new RecordingLogger();

		IReadOnlyList<string> texts = GetTreeParagraphTexts(SurroundedCodeBlock, new MarkdownRenderOptions { Logger = logger }, s_throwingInstaller);

		Assert.AreSequenceEqual(["before", "```lua\nx = 1\n```", "after"], [.. texts]);
		AssertOnlyTheBlockFailureWasReported(logger);
	}

	[TestMethod]
	public void CreateContent_OnlyBlockFails_RendersTheViewerWithItsSource()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: "```lua\nx = 1\n```",
			theme: null,
			options: null,
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreSequenceEqual(["```lua\nx = 1\n```"], [.. GetParagraphTexts(content)]);
		Assert.AreEqual(1, CountTopLevelBlocks(content));
	}

	[TestMethod]
	public void CreateContent_BlockFailsWithoutALogger_StillKeepsTheBlocksAroundIt()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: SurroundedCodeBlock,
			theme: null,
			options: null,
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreEqual(3, GetParagraphTexts(content).Count);
	}

	[TestMethod]
	public void CreateContent_BlockFailsInsideAListItem_KeepsTheListAndItsOtherItems()
	{
		var logger = new RecordingLogger();

		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: "1. first\n2. second\n   ```lua\n   x = 1\n   ```\n3. third",
			theme: null,
			options: new MarkdownRenderOptions { Logger = logger },
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreSequenceEqual(["1.", "2.", "3."], [.. GetListMarkers(content)]);

		string[] texts = [.. GetParagraphTexts(content)];

		Assert.HasCount(4, texts);
		Assert.AreEqual("first", texts[0]);
		Assert.AreEqual("second", texts[1]);
		Assert.Contains("x = 1", texts[2]);
		Assert.AreEqual("third", texts[3]);

		AssertOnlyTheBlockFailureWasReported(logger);
	}

	[TestMethod]
	public void CreateContent_BlockFailsInsideAQuote_KeepsTheQuoteAndItsOtherBlocks()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: "> quoted\n>\n> ```lua\n> x = 1\n> ```",
			theme: null,
			options: null,
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreEqual(2, GetBlockquote(content).BlockCount);
		Assert.AreEqual("quoted", GetParagraphTexts(content)[0]);
	}

	[TestMethod]
	public void CreateContent_SeveralBlocksFail_ReportsEachAndKeepsTheRest()
	{
		var logger = new RecordingLogger();

		SharedControl content = MarkdownRenderer.CreateContent(
			markdown: "```lua\na\n```\n\nmiddle\n\n```lua\nb\n```",
			theme: null,
			options: new MarkdownRenderOptions { Logger = logger },
			customHighlightingInstaller: s_throwingInstaller
		);

		Assert.AreSequenceEqual(["```lua\na\n```", "middle", "```lua\nb\n```"], [.. GetParagraphTexts(content)]);
		Assert.HasCount(2, logger.Entries);
		Assert.IsTrue(logger.Entries.All(entry => entry.EventId.Id == 2003));
	}

	private static void AssertOnlyTheBlockFailureWasReported(RecordingLogger logger)
	{
		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(2003, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("MarkdownCodeBlock", entry.Message);
		Assert.AreEqual("highlighting failure", entry.ExceptionMessage);
	}
}
