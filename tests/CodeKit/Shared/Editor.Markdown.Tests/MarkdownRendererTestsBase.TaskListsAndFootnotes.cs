#if AVALONIAEDIT
using SharedControl = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using SharedControl = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif

public abstract partial class MarkdownRendererTestsBase
{
	[TestMethod]
	public void CreateContent_TaskList_ShowsACheckboxGlyphInPlaceOfTheBullet()
	{
		SharedControl content = MarkdownRenderer.CreateContent("- [ ] open\n- [x] done");

		Assert.AreSequenceEqual(["\u2610 open", "\u2611 done"], [.. GetParagraphTexts(content)]);
		Assert.AreSequenceEqual([string.Empty, string.Empty], [.. GetListMarkers(content)]);
	}

	[TestMethod]
	public void CreateContent_TaskListMixedWithPlainItems_KeepsTheBullets()
	{
		SharedControl content = MarkdownRenderer.CreateContent("- [ ] open\n- plain");

		Assert.AreSequenceEqual(["\u2610 open", "plain"], [.. GetParagraphTexts(content)]);
		Assert.AreSequenceEqual(["\u2022", "\u2022"], [.. GetListMarkers(content)]);
	}

	[TestMethod]
	public void CreateContent_OrderedTaskList_KeepsTheNumbers()
	{
		SharedControl content = MarkdownRenderer.CreateContent("1. [x] done\n2. [ ] open");

		Assert.AreSequenceEqual(["\u2611 done", "\u2610 open"], [.. GetParagraphTexts(content)]);
		Assert.AreSequenceEqual(["1.", "2."], [.. GetListMarkers(content)]);
	}

	[TestMethod]
	public void CreateContent_TaskCheckbox_IsDisplayOnly()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			"- [ ] open\n- [x] done",
			MarkdownRenderTheme.Default,
			new MarkdownRenderOptions { AllowContentInteraction = true }
		);

		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Embedded));
		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Link));
	}

	[TestMethod]
	public void CreateContentTree_TaskList_ShowsACheckboxGlyphInPlaceOfTheBullet()
	{
		IReadOnlyList<string> texts = GetTreeParagraphTexts("- [ ] open\n- [x] done", MarkdownRenderOptions.Default, installer: null);
		Assert.AreSequenceEqual(["\u2610 open", "\u2611 done"], [.. texts]);
	}

	[TestMethod]
	public void CreateContent_Footnotes_ShowSuperscriptReferencesAndTheNotesAfterARule()
	{
		SharedControl content = MarkdownRenderer.CreateContent("One[^a] and two[^b].\n\n[^a]: First note.\n\n[^b]: Second note.");

		Assert.AreSequenceEqual(["One\u00B9 and two\u00B2.", "First note.", "Second note."], [.. GetParagraphTexts(content)]);
		Assert.AreEqual(3, CountTopLevelBlocks(content));
		Assert.IsTrue(FindThematicBreak(content).Height > 0.0);
	}

	[TestMethod]
	public void CreateContentTree_Footnotes_ShowSuperscriptReferencesAndTheNotes()
	{
		IReadOnlyList<string> texts = GetTreeParagraphTexts("One[^a].\n\n[^a]: First note.", MarkdownRenderOptions.Default, installer: null);
		Assert.AreSequenceEqual(["One\u00B9.", "First note."], [.. texts]);
	}

	[TestMethod]
	public void CreateContent_FootnoteReference_IsDisplayTextAndNotALink()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			"One[^a].\n\n[^a]: First note.",
			MarkdownRenderTheme.Default,
			new MarkdownRenderOptions { AllowContentInteraction = true }
		);

		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Link));
		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Embedded));
	}
}
