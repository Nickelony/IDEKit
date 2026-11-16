using Nickelony.CodeKit.Markdown.Model;
#if AVALONIA
using SharedControl = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using SharedControl = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif

public abstract partial class MarkdownRendererTestsBase
{
	[TestMethod]
	public void CreateContent_EmphasisTenThousandLevelsDeep_RendersTheText()
	{
		const int Levels = 10_000;

		SharedControl content = MarkdownRenderer.CreateContent(new string('*', Levels) + "deep" + new string('*', Levels));

		Assert.AreSequenceEqual(["deep"], [.. GetParagraphTexts(content)]);
	}

	[TestMethod]
	public void CreateContent_QuotesPastTheNestingCap_RenderTheText()
	{
		SharedControl content = MarkdownRenderer.CreateContent(
			string.Concat(Enumerable.Repeat("> ", MarkdownDocumentModelBuilder.MaxNestingDepth + 30)) + "buried"
		);

		Assert.AreSequenceEqual(["buried"], [.. GetParagraphTexts(content)]);
	}
}
