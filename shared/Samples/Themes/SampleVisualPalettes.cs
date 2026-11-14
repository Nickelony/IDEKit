using Nickelony.CodeKit.Editor.Media;
#if AVALONIAEDIT
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif

namespace Nickelony.Samples;

/// <summary>Builds the palette that gives the underlines and the gutter markers of the sample the colors of a theme.</summary>
internal static class SampleVisualPalettes
{
	// The default squiggle layout is sized for a pen this thick, so the stroke stays inside its line.
	private const double SquiggleThickness = 1.0;

	private const double HintThickness = 1.4;

	/// <summary>Creates the palette of a theme, which a margin or the renderer of an editor takes through its <c>Apply</c> overload.</summary>
	/// <param name="theme">The theme whose colors the palette carries.</param>
	/// <returns>The palette with a pen or a brush for each visual that the sample themes.</returns>
	internal static EditorVisualPalette Create(SampleTheme theme)
	{
		return new EditorVisualPalette
		{
			ErrorPen = new Pen(theme.Error.ToBrush(), SquiggleThickness),
			WarningPen = new Pen(theme.Warning.ToBrush(), SquiggleThickness),
			InformationPen = new Pen(theme.Keyword.ToBrush(), SquiggleThickness),
			// The dash lengths are multiples of the thickness, so a hint reads as dots beside the solid squiggles.
			HintPen = new Pen(theme.LineNumber.ToBrush(), HintThickness) { DashStyle = new DashStyle([1.0, 3.0], 0.0) },
			BookmarkBrush = theme.Function.ToBrush(),
			ChangeMarkerBrush = theme.Keyword.ToBrush(),
			// The guides sit between the line numbers and the background, so they read as dim in either theme.
			IndentationGuidePen = new Pen(ArgbColor.Blend(theme.LineNumber, theme.Background, 0.55).ToBrush(), 1.0),
			// The guide of the caret's scope reads brighter than the others, between the line numbers and the text.
			ActiveIndentationGuidePen = new Pen(ArgbColor.Blend(theme.LineNumber, theme.Foreground, 0.5).ToBrush(), 1.0),
			// The chevron is a glyph rather than a rule, so it takes the line-number color undimmed.
			FoldingChevronPen = new Pen(theme.LineNumber.ToBrush(), 1.4),
			BracketPairBrushes = [.. theme.BracketPairs.Select(color => (Brush)color.ToBrush())],
			UnmatchedBracketBrush = theme.Error.ToBrush(),
			// The background sits between the text and the editor background, so the pair reads as marked in either theme.
			MatchedBracketBackground = ArgbColor.Blend(theme.Background, theme.Foreground, 0.25).ToBrush(),
			// A find match tints the editor background with the warning color, and the current match takes it fuller.
			FindMatchBrush = ArgbColor.Blend(theme.Background, theme.Warning, 0.35).ToBrush(),
			CurrentFindMatchBrush = ArgbColor.Blend(theme.Background, theme.Warning, 0.7).ToBrush(),
			// The ruler sits beside the editor, so it takes the editor background a step toward the text, and its viewport band is a veil of the text color.
			OverviewRulerBackground = ArgbColor.Blend(theme.Background, theme.Foreground, 0.06).ToBrush(),
			OverviewViewportBrush = new ArgbColor(A: 48, R: theme.Foreground.R, G: theme.Foreground.G, B: theme.Foreground.B).ToBrush(),
			OverviewCaretBrush = ArgbColor.Blend(theme.Background, theme.Foreground, 0.55).ToBrush(),
		};
	}
}
