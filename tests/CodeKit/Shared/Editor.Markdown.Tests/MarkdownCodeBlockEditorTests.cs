#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaEdit.Highlighting;
using Microsoft.Extensions.Logging;
using EditorControl = AvaloniaEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

#else
using System.Windows.Controls;
using ICSharpCode.AvalonEdit.Highlighting;
using Microsoft.Extensions.Logging;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>
/// Pins the toolkit-neutral code-block editor scenarios: the scrolling policy a standalone editor follows, the line-ending normalization,
/// and the alias resolution against the engine's highlighting manager.
/// </summary>
[STATestClass]
public sealed class MarkdownCodeBlockEditorTests
{
	[TestMethod]
	public void CreateCodeBlockEditor_ScrollingDisabled_DisablesTheVerticalScrollBar()
	{
		var options = new MarkdownRenderOptions { AllowScrolling = false };

		EditorControl editor = MarkdownRenderer.CreateCodeBlockEditor(language: "lua", code: "local value = 1", theme: null, options);

		// A standalone editor follows the same scrolling policy as an embedded block.
		Assert.AreEqual(ScrollBarVisibility.Disabled, editor.VerticalScrollBarVisibility);
	}

	[TestMethod]
	public void CreateCodeBlockEditor_DefaultOptions_KeepsTheAutomaticVerticalScrollBar()
	{
		EditorControl editor = MarkdownRenderer.CreateCodeBlockEditor("lua", "local value = 1");
		Assert.AreEqual(ScrollBarVisibility.Auto, editor.VerticalScrollBarVisibility);
	}

	[TestMethod]
	public void CreateCodeBlockEditor_NormalizesLineEndingsAndTrimsOnlyTheTrailingTerminator()
	{
		EditorControl editor = MarkdownRenderer.CreateCodeBlockEditor("lua", "a\r\nb\n\n\n");

		// Only the conventional final terminator is removed; the authored trailing blank lines stay.
		Assert.AreEqual("a\nb\n\n", editor.Text);
	}

	[TestMethod]
	public void CreateCodeBlockEditor_CustomAlias_ResolvesConfiguredHighlighting()
	{
		var options = new MarkdownRenderOptions
		{
			HighlightingAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["mylang"] = ".cs" },
		};

		EditorControl editor = MarkdownRenderer.CreateCodeBlockEditor(language: "mylang", code: "x = 1", theme: null, options);

		Assert.IsNotNull(editor.SyntaxHighlighting);
		Assert.AreSame(HighlightingManager.Instance.GetDefinitionByExtension(".cs"), editor.SyntaxHighlighting);
	}

	[DataRow(14.05, 15.0, DisplayName = "FractionalHeight")]
	[DataRow(16.0, 16.0, DisplayName = "WholeHeight")]
	[TestMethod]
	public void GetEditorLineHeight_UsableReportedHeight_RoundsItUp(double reportedLineHeight, double expected)
	{
		EditorControl editor = MarkdownRenderer.CreateCodeBlockEditor("lua", "local value = 1");
		Assert.AreEqual(expected, MarkdownCodeBlockFactory.GetEditorLineHeight(editor, reportedLineHeight));
	}

	[DataRow(double.NaN, DisplayName = "NaN")]
	[DataRow(0.0, DisplayName = "Zero")]
	[DataRow(-3.0, DisplayName = "Negative")]
	[DataRow(double.PositiveInfinity, DisplayName = "Infinite")]
	[TestMethod]
	public void GetEditorLineHeight_UnusableReportedHeight_MeasuresTheEditorFontInstead(double reportedLineHeight)
	{
		EditorControl small = MarkdownRenderer.CreateCodeBlockEditor("lua", "local value = 1");
		EditorControl large = MarkdownRenderer.CreateCodeBlockEditor("lua", "local value = 1");

		small.FontSize = 10.0;
		large.FontSize = 40.0;

		double smallHeight = MarkdownCodeBlockFactory.GetEditorLineHeight(small, reportedLineHeight);
		double largeHeight = MarkdownCodeBlockFactory.GetEditorLineHeight(large, reportedLineHeight);

		// A line is at least as tall as its font, and a larger font makes a taller line; the reported height does not enter.
		Assert.IsGreaterThanOrEqualTo(small.FontSize, smallHeight);
		Assert.IsGreaterThanOrEqualTo(large.FontSize, largeHeight);
		Assert.IsGreaterThan(smallHeight, largeHeight);
		Assert.AreEqual(Math.Ceiling(smallHeight), smallHeight);
	}
}
