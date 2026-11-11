#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;
#else
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Overview;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif

/// <summary>Holds the brushes and pens of a host's theme for the editor visuals that start with sample colors.</summary>
/// <remarks>
/// A host fills the palette once, then passes each visual it creates to <c>Apply</c>, so the visual shows the theme instead of its sample colors.
/// A member left <see langword="null"/> leaves the visual's own default untouched, because a theme rarely has a color for each visual.
/// </remarks>
public sealed record EditorVisualPalette
{
	/// <summary>The pen for error underlines, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? ErrorPen { get; init; }

	/// <summary>The pen for warning underlines, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? WarningPen { get; init; }

	/// <summary>The pen for information underlines, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? InformationPen { get; init; }

	/// <summary>The pen for hint underlines, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? HintPen { get; init; }

	/// <summary>The pen for the indentation guides, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? IndentationGuidePen { get; init; }

	/// <summary>The pen for the guide of the caret's scope, or <see langword="null"/> to keep the renderer's pen.</summary>
	public Pen? ActiveIndentationGuidePen { get; init; }

	/// <summary>The pen for the folding chevrons, or <see langword="null"/> to keep the margin's pen.</summary>
	public Pen? FoldingChevronPen { get; init; }

	/// <summary>The brush for the bookmark icon, or <see langword="null"/> to keep the margin's brush.</summary>
	public Brush? BookmarkBrush { get; init; }

	/// <summary>The brush for the change markers, or <see langword="null"/> to keep the margin's brush.</summary>
	public Brush? ChangeMarkerBrush { get; init; }

	/// <summary>The brushes of the bracket nesting depths in turn, or <see langword="null"/> to keep the colorizer's brushes.</summary>
	public IReadOnlyList<Brush>? BracketPairBrushes { get; init; }

	/// <summary>The brush for a bracket without a partner, or <see langword="null"/> to keep the colorizer's brush.</summary>
	public Brush? UnmatchedBracketBrush { get; init; }

	/// <summary>The background of the bracket at the caret and its partner, or <see langword="null"/> to keep the colorizer's brush.</summary>
	public Brush? MatchedBracketBackground { get; init; }

	/// <summary>The fill of every find match, or <see langword="null"/> to keep the renderer's brush.</summary>
	public Brush? FindMatchBrush { get; init; }

	/// <summary>The fill of the current find match, or <see langword="null"/> to keep the renderer's brush.</summary>
	public Brush? CurrentFindMatchBrush { get; init; }

	/// <summary>The background of the find bar, or <see langword="null"/> to keep the bar's brush.</summary>
	public Brush? FindBarBackground { get; init; }

	/// <summary>The text brush of the find bar, or <see langword="null"/> to keep the bar's brush.</summary>
	public Brush? FindBarForeground { get; init; }

	/// <summary>The border of the find bar, or <see langword="null"/> to keep the bar's brush.</summary>
	public Brush? FindBarBorderBrush { get; init; }

	/// <summary>The background of the overview ruler, or <see langword="null"/> to keep the ruler's brush.</summary>
	public Brush? OverviewRulerBackground { get; init; }

	/// <summary>
	/// The band that shows the viewport on the overview ruler and its minimap, or <see langword="null"/> to keep the ruler's brush.
	/// </summary>
	public Brush? OverviewViewportBrush { get; init; }

	/// <summary>The mark of the caret line on the overview ruler, or <see langword="null"/> to keep the ruler's brush.</summary>
	public Brush? OverviewCaretBrush { get; init; }

	/// <summary>Assigns each pen of the palette that is set to the matching pen property of the renderer.</summary>
	/// <param name="renderer">The renderer whose pens the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="renderer"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The renderer does not redraw when a pen changes, so a host invalidates the text view afterwards.
	/// </remarks>
	public void Apply(DiagnosticsRenderer renderer)
	{
		ArgumentNullException.ThrowIfNull(renderer);

		if (ErrorPen is { } errorPen)
			renderer.ErrorPen = errorPen;

		if (WarningPen is { } warningPen)
			renderer.WarningPen = warningPen;

		if (InformationPen is { } informationPen)
			renderer.InformationPen = informationPen;

		if (HintPen is { } hintPen)
			renderer.HintPen = hintPen;
	}

	/// <summary>
	/// Assigns <see cref="IndentationGuidePen"/> to <see cref="IndentationGuideRenderer.Pen"/> and <see cref="ActiveIndentationGuidePen"/>
	/// to <see cref="IndentationGuideRenderer.ActivePen"/> when they are set.
	/// </summary>
	/// <param name="renderer">The renderer whose pen the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="renderer"/> is <see langword="null"/>.</exception>
	public void Apply(IndentationGuideRenderer renderer)
	{
		ArgumentNullException.ThrowIfNull(renderer);

		if (IndentationGuidePen is { } guidePen)
			renderer.Pen = guidePen;

		if (ActiveIndentationGuidePen is { } activePen)
			renderer.ActivePen = activePen;
	}

	/// <summary>
	/// Assigns <see cref="BracketPairBrushes"/>, <see cref="UnmatchedBracketBrush"/> and <see cref="MatchedBracketBackground"/> to the matching
	/// properties of the colorizer when they are set.
	/// </summary>
	/// <param name="colorizer">The colorizer whose brushes the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="colorizer"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><see cref="BracketPairBrushes"/> is set and empty, or holds a <see langword="null"/> brush.</exception>
	public void Apply(BracketPairColorizer colorizer)
	{
		ArgumentNullException.ThrowIfNull(colorizer);

		if (BracketPairBrushes is { } pairBrushes)
			colorizer.PairBrushes = pairBrushes;

		if (UnmatchedBracketBrush is { } unmatched)
			colorizer.UnmatchedBrush = unmatched;

		if (MatchedBracketBackground is { } match)
			colorizer.MatchBackground = match;
	}

	/// <summary>Assigns <see cref="FoldingChevronPen"/> to <see cref="FoldingChevronMargin.ChevronPen"/> of the margin when it is set.</summary>
	/// <param name="margin">The margin whose chevron pen the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="margin"/> is <see langword="null"/>.</exception>
	public void Apply(FoldingChevronMargin margin)
	{
		ArgumentNullException.ThrowIfNull(margin);

		if (FoldingChevronPen is { } chevronPen)
			margin.ChevronPen = chevronPen;
	}

	/// <summary>Assigns <see cref="BookmarkBrush"/> to <see cref="LineStatusIconMarginBase.IconBrush"/> of the margin when it is set.</summary>
	/// <param name="margin">The margin whose icon brush the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="margin"/> is <see langword="null"/>.</exception>
	public void Apply(BookmarkMargin margin)
	{
		ArgumentNullException.ThrowIfNull(margin);

		if (BookmarkBrush is { } brush)
			margin.IconBrush = brush;
	}

	/// <summary>Assigns <see cref="ChangeMarkerBrush"/> to <see cref="ChangeMarkerMargin.MarkerBrush"/> of the margin when it is set.</summary>
	/// <param name="margin">The margin whose marker brush the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="margin"/> is <see langword="null"/>.</exception>
	public void Apply(ChangeMarkerMargin margin)
	{
		ArgumentNullException.ThrowIfNull(margin);

		if (ChangeMarkerBrush is { } brush)
			margin.MarkerBrush = brush;
	}

	/// <summary>
	/// Assigns <see cref="FindMatchBrush"/> and <see cref="CurrentFindMatchBrush"/> to the brushes of the renderer when they are set.
	/// </summary>
	/// <param name="renderer">The renderer whose brushes the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="renderer"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The renderer does not redraw when a brush changes, so a host invalidates the text view afterwards.
	/// </remarks>
	public void Apply(FindMatchRenderer renderer)
	{
		ArgumentNullException.ThrowIfNull(renderer);

		if (FindMatchBrush is { } matchBrush)
			renderer.MatchBrush = matchBrush;

		if (CurrentFindMatchBrush is { } currentBrush)
			renderer.CurrentMatchBrush = currentBrush;
	}

	/// <summary>
	/// Assigns <see cref="FindBarBackground"/>, <see cref="FindBarForeground"/> and <see cref="FindBarBorderBrush"/> to the bar when they are set.
	/// </summary>
	/// <param name="bar">The find bar whose brushes the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="bar"/> is <see langword="null"/>.</exception>
	public void Apply(FindBar bar)
	{
		ArgumentNullException.ThrowIfNull(bar);

		if (FindBarBackground is { } background)
			bar.Background = background;

		if (FindBarForeground is { } foreground)
			bar.Foreground = foreground;

		if (FindBarBorderBrush is { } border)
			bar.BorderBrush = border;
	}

	/// <summary>
	/// Assigns the brushes of the diagnostic pens, <see cref="CurrentFindMatchBrush"/> and the overview brushes of the palette to the ruler
	/// when they are set.
	/// </summary>
	/// <param name="ruler">The overview ruler whose brushes the palette sets.</param>
	/// <exception cref="ArgumentNullException"><paramref name="ruler"/> is <see langword="null"/>.</exception>
	public void Apply(OverviewRuler ruler)
	{
		ArgumentNullException.ThrowIfNull(ruler);

		if (OverviewRulerBackground is { } background)
			ruler.Background = background;

		if (OverviewViewportBrush is { } viewport)
			ruler.ViewportBrush = viewport;

		if (OverviewCaretBrush is { } caret)
			ruler.CaretBrush = caret;

		if (CurrentFindMatchBrush is { } findMatch)
			ruler.FindMatchBrush = findMatch;

		if (ErrorPen?.Brush is { } error)
			ruler.ErrorBrush = error;

		if (WarningPen?.Brush is { } warning)
			ruler.WarningBrush = warning;

		if (InformationPen?.Brush is { } information)
			ruler.InformationBrush = information;

		if (HintPen?.Brush is { } hint)
			ruler.HintBrush = hint;
	}
}
