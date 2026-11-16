#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.ColorSpaces;
using SharedControl = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows.Controls;
using Nickelony.Toolkit.ColorSpaces;
using SharedControl = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIA

public abstract partial class MarkdownRendererTestsBase
{
	private static readonly MarkdownRenderOptions s_interactiveOptions = new() { AllowContentInteraction = true };

	/// <summary>
	/// Selects all of the only paragraph in the content and returns the text that copying the selection takes.
	/// </summary>
	protected abstract string SelectAllAndCopy(SharedControl content);

	/// <summary>
	/// Returns the look of the only inline code span in the content, which the content shows as text of its paragraph.
	/// </summary>
	protected abstract RenderedCodeTextLook GetInlineCodeTextLook(SharedControl content);

	/// <summary>
	/// Asserts that the only inline code span in the content, shown as text, uses the font family that a theme names.
	/// </summary>
	protected abstract void AssertInlineCodeTextFontFamilyMatches(string? family, SharedControl content);

	/// <summary>The look of one inline code span that is shown as text.</summary>
	/// <param name="Text">The code text.</param>
	/// <param name="FontSize">The font size of the code text.</param>
	/// <param name="Foreground">The solid color of the code text.</param>
	/// <param name="Background">The solid color behind the code text.</param>
	protected readonly record struct RenderedCodeTextLook(string Text, double FontSize, ArgbColor Foreground, ArgbColor Background);

	[TestMethod]
	public void CreateContent_InlineCodeWithContentInteraction_SelectAllCopiesTheCodeText()
	{
		SharedControl content = MarkdownRenderer.CreateContent("Use `TextEditor` here.", MarkdownRenderTheme.Default, s_interactiveOptions);

		Assert.AreEqual("Use TextEditor here.", SelectAllAndCopy(content));
		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Embedded));
	}

	[TestMethod]
	public void CreateContent_InlineCodeWithContentInteraction_NestedInEmphasisIsCopiedToo()
	{
		SharedControl content = MarkdownRenderer.CreateContent("Use **bold `a`** and `b`.", MarkdownRenderTheme.Default, s_interactiveOptions);

		Assert.AreEqual("Use bold a and b.", SelectAllAndCopy(content));
		Assert.AreEqual(0, CountInlines(content, RenderedInlineKind.Embedded));
	}

	[TestMethod]
	public void CreateContent_InlineCodeWithoutContentInteraction_IsTheBorderedChip()
	{
		SharedControl content = MarkdownRenderer.CreateContent("Use `TextEditor` here.");

		Assert.AreEqual(1, CountInlines(content, RenderedInlineKind.Embedded));
		Assert.IsInstanceOfType<TextBlock>(FindInlineCodeBorder(content).Child);
	}

	[TestMethod]
	public void CreateContent_InlineCodeWithContentInteraction_KeepsTheLookOfTheChipText()
	{
		MarkdownRenderTheme theme = MarkdownRenderTheme.Default with { Foreground = ArgbColor.Black, SurfaceBackground = ArgbColor.White };
		Border chip = FindInlineCodeBorder(MarkdownRenderer.CreateContent("Use `TextEditor` here.", theme));
		SharedControl content = MarkdownRenderer.CreateContent("Use `TextEditor` here.", theme, s_interactiveOptions);

		RenderedCodeTextLook look = GetInlineCodeTextLook(content);

		Assert.AreEqual("TextEditor", look.Text);
		Assert.AreEqual(theme.CodeFontSize, look.FontSize);
		Assert.AreEqual(GetSolidForeground((TextBlock)chip.Child!), look.Foreground);
		Assert.AreEqual(GetSolidBackground(chip), look.Background);

		AssertInlineCodeTextFontFamilyMatches(theme.CodeFontFamily, content);
	}
}
