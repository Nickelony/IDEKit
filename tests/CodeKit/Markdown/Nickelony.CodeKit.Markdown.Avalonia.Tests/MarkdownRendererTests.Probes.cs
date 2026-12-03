using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nickelony.Toolkit.ColorSpaces;
using static Nickelony.CodeKit.Markdown.Avalonia.Tests.MarkdownRendererTestHelpers;
using EditorControl = AvaloniaEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

public sealed partial class MarkdownRendererTests
{
	protected override string GetSingleParagraphText(Control content) => GetText(SingleParagraphBlock(content).Inlines);

	protected override (double FontSize, bool IsBold) GetSingleParagraphFont(Control content)
	{
		TextBlock paragraph = SingleParagraphBlock(content);
		return (paragraph.FontSize, paragraph.FontWeight == FontWeight.Bold);
	}

	protected override int CountInlines(Control content, RenderedInlineKind kind)
	{
		var inlines = FindInlines(content).ToList();

		return kind switch
		{
			RenderedInlineKind.Bold => inlines.OfType<Bold>().Count(),
			RenderedInlineKind.Italic => inlines.OfType<Italic>().Count(),
			RenderedInlineKind.LineBreak => inlines.OfType<LineBreak>().Count(),
			RenderedInlineKind.Embedded => inlines.OfType<InlineUIContainer>().Count(container => container.Child is not MarkdownLinkElement),
			RenderedInlineKind.Link => inlines.OfType<InlineUIContainer>().Count(container => container.Child is MarkdownLinkElement),

			RenderedInlineKind.Strikethrough => inlines
				.OfType<Span>()
				.Count(span => span.TextDecorations is { Count: > 0 } decorations && decorations[0].Location == TextDecorationLocation.Strikethrough),

			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown inline kind."),
		};
	}

	protected override int CountTopLevelBlocks(Control content) => GetBlockPanel(content).Children.Count;

	protected override IReadOnlyList<string> GetParagraphTexts(Control content) => GetParagraphTextsUnder(content);

	protected override IReadOnlyList<string> GetTreeParagraphTexts(
		string markdown,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? installer
	)
	{
		return GetParagraphTextsUnder(
			MarkdownRenderer.CreateContentTree(markdown: markdown, theme: null, options, customHighlightingInstaller: installer)
		);
	}

	protected override Border FindInlineCodeBorder(Control content) => GetInlineCodeBorder(content);

	protected override Border FindCodeBlockBorder(Control content) => GetCodeBlockBorder(content);

	protected override Border FindThematicBreak(Control content) => GetBlockPanel(content).Children.OfType<Border>().Single();

	protected override ArgbColor GetSolidBackground(Border border) => ToArgbColor(((ISolidColorBrush)border.Background!).Color);

	protected override ArgbColor GetSolidForeground(TextBlock textBlock) => ToArgbColor(((ISolidColorBrush)textBlock.Foreground!).Color);

	protected override ArgbColor GetBlockquoteBorderColor(Control content) =>
		ToArgbColor(((ISolidColorBrush)GetBlockPanel(content).Children.OfType<Border>().Single().BorderBrush!).Color);

	protected override void AssertFontFamilyMatches(string? family, TextBlock textBlock)
	{
		Assert.IsNotNull(family);
		Assert.AreEqual(new FontFamily(family).Name, textBlock.FontFamily.Name);
	}

	protected override IReadOnlyList<string> GetListMarkers(Control content) =>
		[.. GetListMarkerBlocks(content).Select(marker => marker.Text ?? string.Empty)];

	protected override IReadOnlyList<(double Top, double Bottom)> GetListItemMargins(Control content) =>
		[.. GetListItemTextBlocks(content).Select(block => (block.Margin.Top, block.Margin.Bottom))];

	protected override (double BarWidth, double TopWidth, int BlockCount) GetBlockquote(Control content)
	{
		Border quote = GetBlockPanel(content).Children.OfType<Border>().Single();
		return (quote.BorderThickness.Left, quote.BorderThickness.Top, ((StackPanel)quote.Child!).Children.Count);
	}

	protected override (int Rows, int Columns) GetTableShape(Control content)
	{
		var grid = (Grid)GetBlockPanel(content).Children.Single();
		return (grid.RowDefinitions.Count, grid.ColumnDefinitions.Count);
	}

	protected override TextAlignment GetTableCellAlignment(Control content, int row, int column)
	{
		var grid = (Grid)GetBlockPanel(content).Children.Single();
		Border cell = grid.Children.OfType<Border>().Single(candidate => Grid.GetRow(candidate) == row && Grid.GetColumn(candidate) == column);

		return ((TextBlock)((StackPanel)cell.Child!).Children[0]).TextAlignment;
	}

	protected override IReadOnlyList<double> GetTableCellBottomMargins(Control content)
	{
		var grid = (Grid)GetBlockPanel(content).Children.Single();
		return [.. grid.Children.OfType<Border>().Select(cell => ((TextBlock)((StackPanel)cell.Child!).Children[0]).Margin.Bottom)];
	}

	protected override bool IsTableCellBold(Control content, int row, int column)
	{
		var grid = (Grid)GetBlockPanel(content).Children.Single();
		Border cell = grid.Children.OfType<Border>().Single(candidate => Grid.GetRow(candidate) == row && Grid.GetColumn(candidate) == column);

		return ((TextBlock)((StackPanel)cell.Child!).Children[0]).FontWeight == FontWeight.Bold;
	}

	protected override IReadOnlyList<(double Top, double Bottom)> GetTopLevelTextMargins(Control content) =>
		[.. GetBlockPanel(content).Children.OfType<TextBlock>().Select(block => (block.Margin.Top, block.Margin.Bottom))];

	protected override (ScrollBarVisibility Vertical, ScrollBarVisibility Horizontal) GetViewerScrollBars(Control content)
	{
		var viewer = (ScrollViewer)content;
		return (viewer.VerticalScrollBarVisibility, viewer.HorizontalScrollBarVisibility);
	}

	protected override (bool Focusable, bool IsTabStop, bool IsSelectable) GetViewerInteraction(Control content) =>
		(content.Focusable, content.IsTabStop, SingleParagraphBlock(content) is SelectableTextBlock);

	protected override (Uri? OpenableUri, string Text, bool Focusable) GetSingleLink(Control content)
	{
		MarkdownLinkElement link = GetLinkElement(content);
		return (link.OpenableUri, GetText(link.Inlines), link.Focusable);
	}

	protected override bool ActivateSingleLink(Control content) =>
		RaisePointerPressed(GetLinkElement(content), PointerUpdateKind.LeftButtonPressed).Handled;

	protected override IReadOnlyList<RenderedLinkLook> GetLinkLooks(Control content)
	{
		return
		[
			.. FindInlines(content)
				.OfType<InlineUIContainer>()
				.Select(container => container.Child)
				.OfType<MarkdownLinkElement>()
				.Select(link => new RenderedLinkLook(
					ShowsHandCursor: !ReferenceEquals(link.Cursor, Cursor.Default),
					Foreground: ToArgbColor(((ISolidColorBrush)link.Foreground!).Color),

					IsUnderlined: link.TextDecorations is { } decorations
						&& decorations.Any(decoration => decoration.Location == TextDecorationLocation.Underline)
				)),
		];
	}

	protected override bool PressPrimaryButtonOn(EditorControl editor) => RaisePointerPressed(editor, PointerUpdateKind.LeftButtonPressed).Handled;

	protected override IReadOnlyList<string> TabThrough(Control content)
	{
		using HostWindow window = AvaloniaTestHost.ShowInHostWindow(content);

		List<string> stops = [];
		IInputElement? first = null;

		for (int press = 0; press < 8; press++)
		{
			// The focused element is read instead of the return value, which is false when the focus lands on a code-block editor.
			_ = window.FocusManager!.TryMoveFocus(NavigationDirection.Next);

			if (window.FocusManager.GetFocusedElement() is not { } focused || focused is Window || ReferenceEquals(focused, first))
				break;

			first ??= focused;

			stops.Add(
				focused switch
				{
					MarkdownLinkElement => LinkStop,
					AvaloniaEdit.Editing.TextArea => EditorStop,
					_ => focused.GetType().Name,
				}
			);
		}

		return stops;
	}

	protected override bool PressPrimaryButtonOnScrollBarOf(EditorControl editor)
	{
		ScrollBar scrollBar = editor.GetVisualDescendants().OfType<ScrollBar>().First(bar => bar.Orientation == Orientation.Vertical);
		return RaisePointerPressed(scrollBar, PointerUpdateKind.LeftButtonPressed).Handled;
	}

	protected override string SelectAllAndCopy(Control content)
	{
		var paragraph = (SelectableTextBlock)SingleParagraphBlock(content);

		paragraph.SelectAll();

		return paragraph.SelectedText;
	}

	protected override RenderedCodeTextLook GetInlineCodeTextLook(Control content)
	{
		Run run = FindCodeTextRun(content);

		return new RenderedCodeTextLook(
			Text: run.Text ?? string.Empty,
			FontSize: run.FontSize,
			Foreground: ToArgbColor(((ISolidColorBrush)run.Foreground!).Color),
			Background: ToArgbColor(((ISolidColorBrush)run.Background!).Color)
		);
	}

	protected override void AssertInlineCodeTextFontFamilyMatches(string? family, Control content)
	{
		Assert.IsNotNull(family);
		Assert.AreEqual(new FontFamily(family).Name, FindCodeTextRun(content).FontFamily.Name);
	}

	private static Run FindCodeTextRun(Control content) => FindInlines(content).OfType<Run>().Single(run => run.Background is not null);

	private static ArgbColor ToArgbColor(Color color) => new(A: color.A, R: color.R, G: color.G, B: color.B);

	// A grid holds a text block directly only for the marker of a list item; a table grid holds borders.
	private static List<string> GetParagraphTextsUnder(Control root)
	{
		var markers = new HashSet<TextBlock>(FindControls(root).OfType<Grid>().SelectMany(grid => grid.Children.OfType<TextBlock>()));
		return [.. FindControls(root).OfType<TextBlock>().Where(block => !markers.Contains(block)).Select(block => GetText(block.Inlines))];
	}

	private static IEnumerable<TextBlock> GetListMarkerBlocks(Control content)
	{
		var list = (StackPanel)GetBlockPanel(content).Children.Single();

		foreach (Grid item in list.Children.OfType<Grid>())
			yield return item.Children.OfType<TextBlock>().Single();
	}

	private static IEnumerable<TextBlock> GetListItemTextBlocks(Control content)
	{
		var list = (StackPanel)GetBlockPanel(content).Children.Single();

		foreach (Grid item in list.Children.OfType<Grid>())
		{
			var itemContent = (StackPanel)item.Children[1];

			foreach (TextBlock block in itemContent.Children.OfType<TextBlock>())
				yield return block;
		}
	}

	private static TextBlock GetCellText(Grid grid, int childIndex)
	{
		var cell = (Border)grid.Children[childIndex];
		var content = (StackPanel)cell.Child!;

		return (TextBlock)content.Children[0];
	}
}
