using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Nickelony.Toolkit.ColorSpaces;
using static Nickelony.CodeKit.Markdown.Wpf.Tests.MarkdownRendererTestHelpers;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;
using List = System.Windows.Documents.List;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

public sealed partial class MarkdownRendererTests
{
	protected override string GetSingleParagraphText(FrameworkElement content) => GetParagraphText(FindAll<Paragraph>(GetDocument(content)).Single());

	protected override (double FontSize, bool IsBold) GetSingleParagraphFont(FrameworkElement content)
	{
		Paragraph paragraph = FindAll<Paragraph>(GetDocument(content)).Single();
		return (paragraph.FontSize, paragraph.FontWeight == FontWeights.Bold);
	}

	protected override int CountInlines(FrameworkElement content, RenderedInlineKind kind)
	{
		FlowDocument document = GetDocument(content);

		return kind switch
		{
			RenderedInlineKind.Bold => FindAll<Bold>(document).Count(),
			RenderedInlineKind.Italic => FindAll<Italic>(document).Count(),
			RenderedInlineKind.LineBreak => FindAll<LineBreak>(document).Count(),
			RenderedInlineKind.Link => FindAll<Hyperlink>(document).Count(),
			RenderedInlineKind.Embedded => FindAll<InlineUIContainer>(document).Count(),

			RenderedInlineKind.Strikethrough => FindAll<Span>(document)
				.Count(span => span.TextDecorations.Count > 0 && span.TextDecorations[0].Location == TextDecorationLocation.Strikethrough),

			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown inline kind."),
		};
	}

	protected override int CountTopLevelBlocks(FrameworkElement content) => GetDocument(content).Blocks.Count;

	protected override IReadOnlyList<string> GetParagraphTexts(FrameworkElement content) =>
		[.. FindAll<Paragraph>(GetDocument(content)).Select(GetParagraphText)];

	protected override IReadOnlyList<string> GetTreeParagraphTexts(
		string markdown,
		MarkdownRenderOptions options,
		CodeBlockHighlightingInstaller? installer
	)
	{
		return
		[
			.. FindAll<Paragraph>(MarkdownRenderer.CreateContentTree(markdown: markdown, theme: null, options, customHighlightingInstaller: installer))
				.Select(GetParagraphText),
		];
	}

	protected override Border FindInlineCodeBorder(FrameworkElement content) => GetInlineCodeBorder(GetDocument(content));

	protected override Border FindCodeBlockBorder(FrameworkElement content) => GetCodeBlockBorder(GetDocument(content));

	protected override Border FindThematicBreak(FrameworkElement content) => (Border)FindAll<BlockUIContainer>(GetDocument(content)).Single().Child;

	protected override ArgbColor GetSolidBackground(Border border) => ToArgbColor(((SolidColorBrush)border.Background).Color);

	protected override ArgbColor GetSolidForeground(TextBlock textBlock) => ToArgbColor(((SolidColorBrush)textBlock.Foreground).Color);

	protected override ArgbColor GetBlockquoteBorderColor(FrameworkElement content) =>
		ToArgbColor(((SolidColorBrush)FindAll<Section>(GetDocument(content)).Single().BorderBrush).Color);

	protected override void AssertFontFamilyMatches(string? family, TextBlock textBlock) => Assert.AreEqual(family, textBlock.FontFamily.Source);

	protected override IReadOnlyList<string> GetListMarkers(FrameworkElement content)
	{
		List list = FindAll<List>(GetDocument(content)).Single();
		List<string> markers = [];

		for (int index = 0; index < list.ListItems.Count; index++)
		{
			markers.Add(
				list.MarkerStyle switch
				{
					TextMarkerStyle.None => string.Empty,
					TextMarkerStyle.Disc => "\u2022",
					TextMarkerStyle.Decimal => (list.StartIndex + index).ToString(CultureInfo.InvariantCulture) + ".",
					_ => throw new InvalidOperationException($"The list uses the unexpected marker style {list.MarkerStyle}."),
				}
			);
		}

		return markers;
	}

	protected override IReadOnlyList<(double Top, double Bottom)> GetListItemMargins(FrameworkElement content)
	{
		List<(double Top, double Bottom)> margins = [];

		foreach (ListItem item in FindAll<ListItem>(GetDocument(content)))
		{
			Thickness margin = ((Paragraph)item.Blocks.FirstBlock!).Margin;
			margins.Add((margin.Top, margin.Bottom));
		}

		return margins;
	}

	protected override (double BarWidth, double TopWidth, int BlockCount) GetBlockquote(FrameworkElement content)
	{
		Section section = FindAll<Section>(GetDocument(content)).Single();
		return (section.BorderThickness.Left, section.BorderThickness.Top, section.Blocks.Count);
	}

	protected override (int Rows, int Columns) GetTableShape(FrameworkElement content)
	{
		Table table = FindAll<Table>(GetDocument(content)).Single();
		return (table.RowGroups[0].Rows.Count, table.RowGroups[0].Rows[0].Cells.Count);
	}

	protected override TextAlignment GetTableCellAlignment(FrameworkElement content, int row, int column)
	{
		Table table = FindAll<Table>(GetDocument(content)).Single();
		return GetFirstCellParagraph(table.RowGroups[0].Rows[row].Cells[column]).TextAlignment;
	}

	protected override IReadOnlyList<double> GetTableCellBottomMargins(FrameworkElement content)
	{
		Table table = FindAll<Table>(GetDocument(content)).Single();
		return [.. table.RowGroups[0].Rows.SelectMany(row => row.Cells).Select(cell => GetFirstCellParagraph(cell).Margin.Bottom)];
	}

	protected override bool IsTableCellBold(FrameworkElement content, int row, int column)
	{
		Table table = FindAll<Table>(GetDocument(content)).Single();
		return GetFirstCellParagraph(table.RowGroups[0].Rows[row].Cells[column]).FontWeight == FontWeights.Bold;
	}

	protected override IReadOnlyList<(double Top, double Bottom)> GetTopLevelTextMargins(FrameworkElement content) =>
		[.. GetDocument(content).Blocks.OfType<Paragraph>().Select(paragraph => (paragraph.Margin.Top, paragraph.Margin.Bottom))];

	protected override (ScrollBarVisibility Vertical, ScrollBarVisibility Horizontal) GetViewerScrollBars(FrameworkElement content)
	{
		var viewer = (FlowDocumentScrollViewer)content;
		return (viewer.VerticalScrollBarVisibility, viewer.HorizontalScrollBarVisibility);
	}

	protected override (bool Focusable, bool IsTabStop, bool IsSelectable) GetViewerInteraction(FrameworkElement content)
	{
		var viewer = (FlowDocumentScrollViewer)content;
		return (viewer.Focusable, viewer.IsTabStop, viewer.IsSelectionEnabled);
	}

	protected override (Uri? OpenableUri, string Text, bool Focusable) GetSingleLink(FrameworkElement content)
	{
		Hyperlink hyperlink = FindAll<Hyperlink>(GetDocument(content)).Single();
		return (hyperlink.NavigateUri, GetHyperlinkText(hyperlink), hyperlink.Focusable);
	}

	protected override bool ActivateSingleLink(FrameworkElement content)
	{
		Hyperlink hyperlink = FindAll<Hyperlink>(GetDocument(content)).Single();

		var clickEvent = new RoutedEventArgs(Hyperlink.ClickEvent);
		hyperlink.RaiseEvent(clickEvent);

		return clickEvent.Handled;
	}

	protected override IReadOnlyList<RenderedLinkLook> GetLinkLooks(FrameworkElement content)
	{
		return
		[
			.. FindAll<Hyperlink>(GetDocument(content))
				.Select(hyperlink => new RenderedLinkLook(
					ShowsHandCursor: Equals(hyperlink.Cursor, Cursors.Hand),
					Foreground: ToArgbColor(((SolidColorBrush)hyperlink.Foreground).Color),
					IsUnderlined: hyperlink.TextDecorations.Any(decoration => decoration.Location == TextDecorationLocation.Underline)
				)),
		];
	}

	protected override IReadOnlyList<string> TabThrough(FrameworkElement content)
	{
		using HostWindow window = WpfTestHost.ShowInHostWindow(content);

		List<string> stops = [];
		IInputElement? first = null;

		window.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

		for (int press = 0; press < 8; press++)
		{
			if (Keyboard.FocusedElement is not { } focused || focused is Window || ReferenceEquals(focused, first))
				break;

			first ??= focused;

			stops.Add(
				focused switch
				{
					Hyperlink => LinkStop,
					ICSharpCode.AvalonEdit.Editing.TextArea => EditorStop,
					_ => focused.GetType().Name,
				}
			);

			window.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
		}

		return stops;
	}

	protected override bool PressPrimaryButtonOn(EditorControl editor) => RaisePreviewMouseLeftButtonDown(editor);

	protected override bool PressPrimaryButtonOnScrollBarOf(EditorControl editor)
	{
		ScrollBar scrollBar = WpfTestHost.FindVisualDescendants<ScrollBar>(editor).First(bar => bar.Orientation == Orientation.Vertical);

		// A block's editor lives in an island of the flow document, and an event raised on an element inside the editor does not route out to the
		// editor from there, so the press is raised on the editor, where the handler listens, with the scroll bar as the original source.
		return RaisePreviewMouseLeftButtonDown(listener: editor, originalSource: scrollBar);
	}

	protected override string SelectAllAndCopy(FrameworkElement content)
	{
		var viewer = (FlowDocumentScrollViewer)content;

		viewer.ApplyTemplate();
		viewer.Selection.Select(viewer.Document.ContentStart, viewer.Document.ContentEnd);

		// The selection of a paragraph ends with the paragraph break, which is not text of the paragraph.
		return viewer.Selection.Text.TrimEnd('\r', '\n');
	}

	protected override RenderedCodeTextLook GetInlineCodeTextLook(FrameworkElement content)
	{
		Run run = FindAll<Run>(GetDocument(content)).Single(candidate => candidate.Background is not null);

		return new RenderedCodeTextLook(
			Text: run.Text,
			FontSize: run.FontSize,
			Foreground: ToArgbColor(((SolidColorBrush)run.Foreground).Color),
			Background: ToArgbColor(((SolidColorBrush)run.Background).Color)
		);
	}

	protected override void AssertInlineCodeTextFontFamilyMatches(string? family, FrameworkElement content) =>
		Assert.AreEqual(family, FindAll<Run>(GetDocument(content)).Single(candidate => candidate.Background is not null).FontFamily.Source);

	private static ArgbColor ToArgbColor(Color color) => new(A: color.A, R: color.R, G: color.G, B: color.B);

	private static FlowDocument GetDocument(FrameworkElement content) => ((FlowDocumentScrollViewer)content).Document;
}
