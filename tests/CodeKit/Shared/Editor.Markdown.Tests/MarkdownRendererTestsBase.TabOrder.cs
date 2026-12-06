#if AVALONIA
using SharedControl = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using SharedControl = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

public abstract partial class MarkdownRendererTestsBase
{
	protected const string LinkStop = "link";
	protected const string EditorStop = "editor";

	/// <summary>
	/// Shows the content in a host window and presses Tab until the focus comes back to where it started
	/// or leaves the content, and names each element that took the focus: <see cref="LinkStop"/> for a link,
	/// <see cref="EditorStop"/> for a code-block editor and another word for any other.
	/// </summary>
	protected abstract IReadOnlyList<string> TabThrough(SharedControl content);

	[TestMethod]
	public void CreateContent_AllowLinkFocusWithoutContentInteraction_ReachesTheOpenableLinkWithTab()
	{
		var options = new MarkdownRenderOptions { AllowLinkFocus = true, TryOpenLink = _ => true };

		IReadOnlyList<string> stops = TabThrough(
			MarkdownRenderer.CreateContent("See [docs](https://example.com) now.", MarkdownRenderTheme.Default, options)
		);

		Assert.AreSequenceEqual([LinkStop], stops);
	}

	[TestMethod]
	public void CreateContent_LinkWithoutAllowLinkFocusOrContentInteraction_IsNotReachedWithTab()
	{
		IReadOnlyList<string> stops = TabThrough(
			MarkdownRenderer.CreateContent("See [docs](https://example.com) now.", MarkdownRenderTheme.Default, WithOpener())
		);

		Assert.DoesNotContain(LinkStop, stops);
	}

	[TestMethod]
	public void CreateContent_CodeBlockFocusTabStop_ReachesTheEditorWithTab_AndTheOtherModesDoNot()
	{
		const string markdown = "```lua\nprint(1)\n```";

		var tabStop = new MarkdownRenderOptions { CodeBlockFocus = MarkdownCodeBlockFocusMode.TabStop };
		var focusable = new MarkdownRenderOptions { CodeBlockFocus = MarkdownCodeBlockFocusMode.Focusable };

		Assert.AreSequenceEqual([EditorStop], TabThrough(MarkdownRenderer.CreateContent(markdown, MarkdownRenderTheme.Default, tabStop)));
		Assert.DoesNotContain(EditorStop, TabThrough(MarkdownRenderer.CreateContent(markdown, MarkdownRenderTheme.Default, focusable)));
		Assert.DoesNotContain(EditorStop, TabThrough(MarkdownRenderer.CreateContent(markdown)));
	}
}
