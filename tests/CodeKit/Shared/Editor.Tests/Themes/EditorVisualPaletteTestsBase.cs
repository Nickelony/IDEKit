#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Overview;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>The shared <see cref="EditorVisualPalette"/> scenarios that run identically across the editor bindings.</summary>
public abstract class EditorVisualPaletteTestsBase
{
	[TestMethod]
	public void Apply_ToARenderer_AssignsEachPenOfThePalette()
	{
		EditorVisualPalette palette = new()
		{
			ErrorPen = CreatePen(Colors.Red),
			WarningPen = CreatePen(Colors.Orange),
			InformationPen = CreatePen(Colors.Blue),
			HintPen = CreatePen(Colors.Gray),
		};

		var renderer = new DiagnosticsRenderer(new TextView());

		palette.Apply(renderer);

		Assert.AreSame(palette.ErrorPen, renderer.ErrorPen);
		Assert.AreSame(palette.WarningPen, renderer.WarningPen);
		Assert.AreSame(palette.InformationPen, renderer.InformationPen);
		Assert.AreSame(palette.HintPen, renderer.HintPen);
	}

	[TestMethod]
	public void Apply_ToAFindMatchRenderer_AssignsTheMatchBrushes()
	{
		EditorVisualPalette palette = new() { FindMatchBrush = new SolidColorBrush(Colors.Gold), CurrentFindMatchBrush = new SolidColorBrush(Colors.Orange) };
		var renderer = new FindMatchRenderer(new FindController(), new TextView());

		palette.Apply(renderer);

		Assert.AreSame(palette.FindMatchBrush, renderer.MatchBrush);
		Assert.AreSame(palette.CurrentFindMatchBrush, renderer.CurrentMatchBrush);
	}

	[TestMethod]
	public void Apply_ToAnOverviewRuler_AssignsTheDiagnosticBrushesAndTheOverviewBrushes()
	{
		EditorVisualPalette palette = new()
		{
			ErrorPen = CreatePen(Colors.Red),
			WarningPen = CreatePen(Colors.Orange),
			OverviewRulerBackground = new SolidColorBrush(Colors.Black),
			OverviewViewportBrush = new SolidColorBrush(Colors.Gray),
			OverviewCaretBrush = new SolidColorBrush(Colors.White),
			CurrentFindMatchBrush = new SolidColorBrush(Colors.Gold),
		};

		var ruler = new OverviewRuler(new TextEditor());

		palette.Apply(ruler);

		Assert.AreSame(palette.ErrorPen.Brush, ruler.ErrorBrush);
		Assert.AreSame(palette.WarningPen.Brush, ruler.WarningBrush);
		Assert.AreSame(palette.OverviewRulerBackground, ruler.Background);
		Assert.AreSame(palette.OverviewViewportBrush, ruler.ViewportBrush);
		Assert.AreSame(palette.OverviewCaretBrush, ruler.CaretBrush);
		Assert.AreSame(palette.CurrentFindMatchBrush, ruler.FindMatchBrush);
	}

	[TestMethod]
	public void Apply_ToAFindBar_AssignsTheBarBrushes()
	{
		EditorVisualPalette palette = new()
		{
			FindBarBackground = new SolidColorBrush(Colors.Black),
			FindBarForeground = new SolidColorBrush(Colors.White),
			FindBarBorderBrush = new SolidColorBrush(Colors.Gray),
		};

		var bar = new FindBar(new TextEditor());

		palette.Apply(bar);

		Assert.AreSame(palette.FindBarBackground, bar.Background);
		Assert.AreSame(palette.FindBarForeground, bar.Foreground);
		Assert.AreSame(palette.FindBarBorderBrush, bar.BorderBrush);
	}

	[TestMethod]
	public void Apply_ToAnIndentationGuideRenderer_AssignsTheGuidePen()
	{
		EditorVisualPalette palette = new() { IndentationGuidePen = CreatePen(Colors.Gray) };
		var renderer = new IndentationGuideRenderer();

		palette.Apply(renderer);

		Assert.AreSame(palette.IndentationGuidePen, renderer.Pen);
	}

	[TestMethod]
	public void Apply_ToAnIndentationGuideRenderer_AssignsTheActiveGuidePen()
	{
		EditorVisualPalette palette = new() { ActiveIndentationGuidePen = CreatePen(Colors.White) };
		var renderer = new IndentationGuideRenderer();

		palette.Apply(renderer);

		Assert.AreSame(palette.ActiveIndentationGuidePen, renderer.ActivePen);
		Assert.AreSame(IndentationGuideRenderer.SamplePen, renderer.Pen);
	}

	[TestMethod]
	public void Apply_ToABracketPairColorizer_AssignsTheBracketBrushes()
	{
		var depthBrushes = new[] { new SolidColorBrush(Colors.Gold), new SolidColorBrush(Colors.Orchid) };

		EditorVisualPalette palette = new()
		{
			BracketPairBrushes = depthBrushes,
			UnmatchedBracketBrush = new SolidColorBrush(Colors.Red),
			MatchedBracketBackground = new SolidColorBrush(Colors.Gray),
		};

		using var colorizer = new BracketPairColorizer(new TextArea());

		palette.Apply(colorizer);

		CollectionAssert.AreEqual(depthBrushes, colorizer.PairBrushes.ToArray());

		Assert.AreSame(palette.UnmatchedBracketBrush, colorizer.UnmatchedBrush);
		Assert.AreSame(palette.MatchedBracketBackground, colorizer.MatchBackground);
	}

	[TestMethod]
	public void Apply_AnEmptyPalette_LeavesTheBracketBrushesOfAColorizer()
	{
		using var colorizer = new BracketPairColorizer(new TextArea());

		var before = colorizer.PairBrushes;

		new EditorVisualPalette().Apply(colorizer);

		Assert.AreSame(before, colorizer.PairBrushes);
	}

	[TestMethod]
	public void Apply_ToABookmarkMargin_AssignsTheBookmarkBrush()
	{
		EditorVisualPalette palette = new() { BookmarkBrush = new SolidColorBrush(Colors.Green) };
		BookmarkMargin margin = CreateBookmarkMargin();

		palette.Apply(margin);

		Assert.AreSame(palette.BookmarkBrush, margin.IconBrush);
	}

	[TestMethod]
	public void Apply_ToAFoldingChevronMargin_AssignsTheChevronPen()
	{
		EditorVisualPalette palette = new() { FoldingChevronPen = CreatePen(Colors.Gray) };
		var margin = new FoldingChevronMargin();

		palette.Apply(margin);

		Assert.AreSame(palette.FoldingChevronPen, margin.ChevronPen);
	}

	[TestMethod]
	public void Apply_ToAChangeMarkerMargin_AssignsTheChangeMarkerBrush()
	{
		EditorVisualPalette palette = new() { ChangeMarkerBrush = new SolidColorBrush(Colors.Purple) };
		ChangeMarkerMargin margin = CreateChangeMarkerMargin();

		palette.Apply(margin);

		Assert.AreSame(palette.ChangeMarkerBrush, margin.MarkerBrush);
	}

	[TestMethod]
	public void Apply_APartlyFilledPalette_LeavesTheOtherPensOfTheRendererAlone()
	{
		EditorVisualPalette palette = new() { WarningPen = CreatePen(Colors.Orange) };
		var renderer = new DiagnosticsRenderer(new TextView());

		palette.Apply(renderer);

		Assert.AreSame(palette.WarningPen, renderer.WarningPen);
		Assert.AreSame(DiagnosticsRenderer.SampleErrorPen, renderer.ErrorPen);
		Assert.AreSame(DiagnosticsRenderer.SampleInformationPen, renderer.InformationPen);
		Assert.AreSame(DiagnosticsRenderer.SampleHintPen, renderer.HintPen);
	}

	[TestMethod]
	public void Apply_APaletteWithoutTheBrushOfAMargin_LeavesTheSampleBrushOfThatMargin()
	{
		EditorVisualPalette palette = new() { ErrorPen = CreatePen(Colors.Red) };
		BookmarkMargin bookmarks = CreateBookmarkMargin();
		ChangeMarkerMargin changes = CreateChangeMarkerMargin();

		palette.Apply(bookmarks);
		palette.Apply(changes);

		Assert.AreSame(BookmarkMargin.SampleIconBrush, bookmarks.IconBrush);
		Assert.AreSame(ChangeMarkerMargin.SampleMarkerBrush, changes.MarkerBrush);
	}

	[TestMethod]
	public void Apply_AnEmptyPalette_LeavesEveryVisualWithItsSampleColors()
	{
		var renderer = new DiagnosticsRenderer(new TextView());
		var guides = new IndentationGuideRenderer();
		var folding = new FoldingChevronMargin();

		BookmarkMargin bookmarks = CreateBookmarkMargin();
		ChangeMarkerMargin changes = CreateChangeMarkerMargin();

		EditorVisualPalette palette = new();

		palette.Apply(renderer);
		palette.Apply(guides);
		palette.Apply(folding);
		palette.Apply(bookmarks);
		palette.Apply(changes);

		Assert.AreSame(DiagnosticsRenderer.SampleErrorPen, renderer.ErrorPen);
		Assert.AreSame(DiagnosticsRenderer.SampleWarningPen, renderer.WarningPen);
		Assert.AreSame(DiagnosticsRenderer.SampleInformationPen, renderer.InformationPen);
		Assert.AreSame(DiagnosticsRenderer.SampleHintPen, renderer.HintPen);
		Assert.AreSame(IndentationGuideRenderer.SamplePen, guides.Pen);
		Assert.AreSame(IndentationGuideRenderer.SampleActivePen, guides.ActivePen);
		Assert.AreSame(FoldingChevronMargin.SampleChevronPen, folding.ChevronPen);
		Assert.AreSame(BookmarkMargin.SampleIconBrush, bookmarks.IconBrush);
		Assert.AreSame(ChangeMarkerMargin.SampleMarkerBrush, changes.MarkerBrush);
	}

	[TestMethod]
	public void Apply_ANullVisual_IsRejected()
	{
		EditorVisualPalette palette = new();

		Assert.ThrowsExactly<ArgumentNullException>(() => palette.Apply((DiagnosticsRenderer)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => palette.Apply((IndentationGuideRenderer)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => palette.Apply((FoldingChevronMargin)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => palette.Apply((BookmarkMargin)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => palette.Apply((ChangeMarkerMargin)null!));
	}

	private static Pen CreatePen(Color color) => new(new SolidColorBrush(color), 1.5);

	private static BookmarkMargin CreateBookmarkMargin()
	{
		var source = new StubLineStatusSource(() => null, []);
		return new BookmarkMargin(source, source);
	}

	private static ChangeMarkerMargin CreateChangeMarkerMargin() => new(new StubLineStatusSource(() => null, []));
}
