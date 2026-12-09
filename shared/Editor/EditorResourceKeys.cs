#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using ResourceKey = string;

namespace Nickelony.CodeKit.Editor.Avalonia;

#else
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Nickelony.CodeKit.Editor.Wpf.CharacterMarks;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Overview;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.Editor.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the editor theme, and the addresses of the theme files.</summary>
/// <remarks>
/// <para>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it. A value that no resource defines falls back to the default that the property documents.
/// </para>
/// <para>
/// The keys of <see cref="EditorSurface"/> style the text editor, its text area
/// and its text view, which the engine owns and the theme can reach only through a style. WPF names the three
/// styles with the keys that end in <c>Style</c>, and Avalonia selects the style class <c>EditorSurfaceStyleClass</c>
/// that <see cref="EditorSurface.ApplyStyle"/> adds.
/// </para>
/// </remarks>
public static class EditorResourceKeys
{
	/// <summary>The background of the text editor.</summary>
	public static ResourceKey EditorSurfaceBackground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceBackground));

	/// <summary>The color of the text of the text editor that no colorizer styles.</summary>
	public static ResourceKey EditorSurfaceForeground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceForeground));

	/// <summary>The color of the line numbers.</summary>
	public static ResourceKey EditorSurfaceLineNumbersForeground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceLineNumbersForeground));

	/// <summary>
	/// The color of the number of the line with the caret, which stands out from the other line numbers.
	/// </summary>
	public static ResourceKey EditorSurfaceLineNumbersForegroundActive { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceLineNumbersForegroundActive));

	/// <summary>The fill of the thumb of a scroll bar of the editor.</summary>
	public static ResourceKey EditorSurfaceScrollBarThumbBackground { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceScrollBarThumbBackground));

	/// <summary>The fill of the thumb of a scroll bar of the editor while the pointer is over it.</summary>
	public static ResourceKey EditorSurfaceScrollBarThumbBackgroundHover { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceScrollBarThumbBackgroundHover));

	/// <summary>The fill of the thumb of a scroll bar of the editor while it is dragged.</summary>
	public static ResourceKey EditorSurfaceScrollBarThumbBackgroundPressed { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceScrollBarThumbBackgroundPressed));

	/// <summary>
	/// The width of the vertical scroll bar of the editor and the height of the horizontal one, as a <c>double</c>
	/// in device-independent pixels.
	/// </summary>
	public static ResourceKey EditorSurfaceScrollBarThickness { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceScrollBarThickness));

	/// <summary>The fill of the selected text.</summary>
	public static ResourceKey EditorSurfaceSelectionBrush { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceSelectionBrush));

	/// <summary>
	/// The background of the line with the caret, which the editor shows while its option to highlight the current line
	/// is on.
	/// </summary>
	public static ResourceKey EditorSurfaceCurrentLineBackground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceCurrentLineBackground));

	/// <summary>The corner radius of the selection, as a <c>double</c> in device-independent pixels.</summary>
	public static ResourceKey EditorSurfaceSelectionRadius { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceSelectionRadius));

	/// <summary>
	/// The outline brush of the line with the caret, which the editor shows while its option to highlight the current
	/// line is on.
	/// </summary>
	public static ResourceKey EditorSurfaceCurrentLineOutlineBrush { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceCurrentLineOutlineBrush));

	/// <summary>
	/// The thickness of the outline of the line with the caret, as a <c>double</c> in device-independent pixels;
	/// <c>0</c> draws no outline.
	/// </summary>
	public static ResourceKey EditorSurfaceCurrentLineOutlineThickness { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceCurrentLineOutlineThickness));

	/// <summary>The color of the text of a link that the pointer can follow.</summary>
	public static ResourceKey EditorSurfaceLinkForeground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceLinkForeground));

	/// <summary>
	/// The color of the text that stands for a folded block, which the engine holds in one static brush that a style
	/// cannot reach.
	/// </summary>
	public static ResourceKey EditorSurfaceFoldingPlaceholderForeground { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceFoldingPlaceholderForeground));

	/// <summary>The brush that the find bar paints as its background, which the theme files set.</summary>
	public static ResourceKey FindBarBackground { get; } = Create(typeof(FindBar), nameof(FindBarBackground));

	/// <summary>The color of the text and the glyphs of the find bar.</summary>
	public static ResourceKey FindBarForeground { get; } = Create(typeof(FindBar), nameof(FindBarForeground));

	/// <summary>The brush that the find bar paints as its border, which the theme files set.</summary>
	public static ResourceKey FindBarBorderBrush { get; } = Create(typeof(FindBar), nameof(FindBarBorderBrush));

	/// <summary>The thickness of the border of the find bar, as a <c>Thickness</c>.</summary>
	public static ResourceKey FindBarBorderThickness { get; } = Create(typeof(FindBar), nameof(FindBarBorderThickness));

	/// <summary>The space between the border of the find bar and its boxes, as a <c>Thickness</c>.</summary>
	public static ResourceKey FindBarPadding { get; } = Create(typeof(FindBar), nameof(FindBarPadding));

	/// <summary>The corner radius of the find bar, as a <c>CornerRadius</c>.</summary>
	public static ResourceKey FindBarCornerRadius { get; } = Create(typeof(FindBar), nameof(FindBarCornerRadius));

	/// <summary>The background of the query box and the replace box.</summary>
	public static ResourceKey FindBarInputBackground { get; } = Create(typeof(FindBar), nameof(FindBarInputBackground));

	/// <summary>The color of the text of the query box and the replace box.</summary>
	public static ResourceKey FindBarInputForeground { get; } = Create(typeof(FindBar), nameof(FindBarInputForeground));

	/// <summary>The border brush of the query box and the replace box at rest.</summary>
	public static ResourceKey FindBarInputBorderBrush { get; } = Create(typeof(FindBar), nameof(FindBarInputBorderBrush));

	/// <summary>
	/// The border brush of the query box and the replace box while the keyboard is in the box or on a switch inside it.
	/// </summary>
	public static ResourceKey FindBarInputBorderBrushFocused { get; } = Create(typeof(FindBar), nameof(FindBarInputBorderBrushFocused));

	/// <summary>The background of a button or a switch of the find bar while the pointer is over it.</summary>
	public static ResourceKey FindBarButtonBackgroundHover { get; } = Create(typeof(FindBar), nameof(FindBarButtonBackgroundHover));

	/// <summary>The color of the glyph of a button or a switch of the find bar while the pointer is over it.</summary>
	public static ResourceKey FindBarButtonForegroundHover { get; } = Create(typeof(FindBar), nameof(FindBarButtonForegroundHover));

	/// <summary>The background of a button or a switch of the find bar while it is pressed.</summary>
	public static ResourceKey FindBarButtonBackgroundPressed { get; } = Create(typeof(FindBar), nameof(FindBarButtonBackgroundPressed));

	/// <summary>The color of the glyph of a button or a switch of the find bar while it is pressed.</summary>
	public static ResourceKey FindBarButtonForegroundPressed { get; } = Create(typeof(FindBar), nameof(FindBarButtonForegroundPressed));

	/// <summary>The background of a switch of the find bar while it is on.</summary>
	public static ResourceKey FindBarToggleBackgroundChecked { get; } = Create(typeof(FindBar), nameof(FindBarToggleBackgroundChecked));

	/// <summary>
	/// The border brush of a switch of the find bar while it is on, which is transparent while it is off.
	/// </summary>
	public static ResourceKey FindBarToggleBorderBrushChecked { get; } = Create(typeof(FindBar), nameof(FindBarToggleBorderBrushChecked));

	/// <summary>The color of the glyph of a switch of the find bar while it is on.</summary>
	public static ResourceKey FindBarToggleForegroundChecked { get; } = Create(typeof(FindBar), nameof(FindBarToggleForegroundChecked));

	/// <summary>The border brush of a button or a switch of the find bar while it has the keyboard focus.</summary>
	public static ResourceKey FindBarButtonBorderBrushFocused { get; } = Create(typeof(FindBar), nameof(FindBarButtonBorderBrushFocused));

	/// <summary>
	/// The icon of the switch that matches case, as a <c>Geometry</c> in a box of 16 by 16 that the bar strokes.
	/// </summary>
	public static ResourceKey FindBarMatchCaseIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarMatchCaseIconGeometry));

	/// <summary>The icon of the switch that matches whole words, as a <c>Geometry</c> in a box of 16 by 16.</summary>
	public static ResourceKey FindBarMatchWholeWordIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarMatchWholeWordIconGeometry));

	/// <summary>
	/// The icon of the switch that reads the query as a regular expression, as a <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarUseRegexIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarUseRegexIconGeometry));

	/// <summary>
	/// The icon of the switch that keeps the case of a replaced match, as a <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarPreserveCaseIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarPreserveCaseIconGeometry));

	/// <summary>
	/// The icon of the button that steps to the next match and of the Find Next item of its menu, as a <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarNextIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarNextIconGeometry));

	/// <summary>
	/// The icon that the button of the next match shows while the bar steps backward, and of the Find Previous item of its menu, as a
	/// <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarPreviousIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarPreviousIconGeometry));

	/// <summary>The icon of the Find All item of the menu of the split button, as a <c>Geometry</c> in a box of 16 by 16.</summary>
	public static ResourceKey FindBarFindAllIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarFindAllIconGeometry));

	/// <summary>The icon of the button that closes the bar, as a <c>Geometry</c> in a box of 16 by 16.</summary>
	public static ResourceKey FindBarCloseIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarCloseIconGeometry));

	/// <summary>
	/// The icon of the button that replaces the current match, as a <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarReplaceIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarReplaceIconGeometry));

	/// <summary>The icon of the button that replaces every match, as a <c>Geometry</c> in a box of 16 by 16.</summary>
	public static ResourceKey FindBarReplaceAllIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarReplaceAllIconGeometry));

	/// <summary>
	/// The icon of the chevron that shows the replace row while the row is hidden, as a <c>Geometry</c> in a box of 16
	/// by 16.
	/// </summary>
	public static ResourceKey FindBarReplaceCollapsedIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarReplaceCollapsedIconGeometry));

	/// <summary>
	/// The icon of the chevron that hides the replace row while the row is shown, as a <c>Geometry</c> in a box of 16
	/// by 16.
	/// </summary>
	public static ResourceKey FindBarReplaceExpandedIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarReplaceExpandedIconGeometry));

	/// <summary>
	/// The narrowest width of the find bar, as a <c>double</c> in device-independent pixels; the bar is this wide until the user drags the resize grip.
	/// </summary>
	public static ResourceKey FindBarMinWidth { get; } = Create(typeof(FindBar), nameof(FindBarMinWidth));

	/// <summary>
	/// The icon of a button that opens a list below it (the recent texts of a box, and the menu of the split button), as a <c>Geometry</c> in a box of 16 by 16.
	/// </summary>
	public static ResourceKey FindBarDropDownIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarDropDownIconGeometry));

	/// <summary>The icon of the grip at the bottom left corner that sets the width of the bar, as a <c>Geometry</c> in a box of 16 by 16.</summary>
	public static ResourceKey FindBarResizeGripIconGeometry { get; } = Create(typeof(FindBar), nameof(FindBarResizeGripIconGeometry));

	/// <summary>
	/// The color of the match counter while it reports a problem, such as no results or an invalid pattern.
	/// </summary>
	public static ResourceKey FindBarSummaryForegroundProblem { get; } = Create(typeof(FindBar), nameof(FindBarSummaryForegroundProblem));

	/// <summary>The fill of every find match.</summary>
	public static ResourceKey FindMatchRendererMatchBrush { get; } = Create(typeof(FindMatchRenderer), nameof(FindMatchRendererMatchBrush));

	/// <summary>The fill of the current find match.</summary>
	public static ResourceKey FindMatchRendererMatchBrushCurrent { get; } =
		Create(typeof(FindMatchRenderer), nameof(FindMatchRendererMatchBrushCurrent));

	/// <summary>The background of the diff panel, which shows around its editors.</summary>
	public static ResourceKey DiffPanelBackground { get; } = Create(typeof(DiffPanel), nameof(DiffPanelBackground));

	/// <summary>The background of the bar between the two editors of a side-by-side diff.</summary>
	public static ResourceKey DiffPanelSplitterBackground { get; } = Create(typeof(DiffPanel), nameof(DiffPanelSplitterBackground));

	/// <summary>
	/// The background of a line that the modified side of a diff added; a translucent fill, so the text
	/// and the selection show through.
	/// </summary>
	public static ResourceKey DiffPanelAddedLineBrush { get; } = Create(typeof(DiffPanel), nameof(DiffPanelAddedLineBrush));

	/// <summary>
	/// The background of a changed inline run on the modified side of a diff, which stands out from the tint of its line.
	/// </summary>
	public static ResourceKey DiffPanelAddedInlineBrush { get; } = Create(typeof(DiffPanel), nameof(DiffPanelAddedInlineBrush));

	/// <summary>The background of a line that the original side of a diff has and the modified side lacks.</summary>
	public static ResourceKey DiffPanelRemovedLineBrush { get; } = Create(typeof(DiffPanel), nameof(DiffPanelRemovedLineBrush));

	/// <summary>The background of a changed inline run on the original side of a diff.</summary>
	public static ResourceKey DiffPanelRemovedInlineBrush { get; } = Create(typeof(DiffPanel), nameof(DiffPanelRemovedInlineBrush));

	/// <summary>
	/// The fill of the revert, stage, accept and reject icons in the gutters of a diff, a merge and an inline review.
	/// </summary>
	public static ResourceKey DiffPanelActionIconBrush { get; } = Create(typeof(DiffPanel), nameof(DiffPanelActionIconBrush));

	/// <summary>The background of the merge panel, which shows around its editors.</summary>
	public static ResourceKey MergePanelBackground { get; } = Create(typeof(MergePanel), nameof(MergePanelBackground));

	/// <summary>The background of the bars between the editors of a merge.</summary>
	public static ResourceKey MergePanelSplitterBackground { get; } = Create(typeof(MergePanel), nameof(MergePanelSplitterBackground));

	/// <summary>The background of the caption above an editor of a merge.</summary>
	public static ResourceKey MergePanelCaptionBackground { get; } = Create(typeof(MergePanel), nameof(MergePanelCaptionBackground));

	/// <summary>The color of the text of the caption above an editor of a merge.</summary>
	public static ResourceKey MergePanelCaptionForeground { get; } = Create(typeof(MergePanel), nameof(MergePanelCaptionForeground));

	/// <summary>The background of the lines of a conflict that a merge has no decision for.</summary>
	public static ResourceKey MergePanelConflictLineBrush { get; } = Create(typeof(MergePanel), nameof(MergePanelConflictLineBrush));

	/// <summary>The background of the lines of a conflict that a merge has a decision for.</summary>
	public static ResourceKey MergePanelResolvedLineBrush { get; } = Create(typeof(MergePanel), nameof(MergePanelResolvedLineBrush));

	/// <summary>
	/// The opacity of the text that a diagnostic tags as unnecessary; a <c>double</c> from <c>0</c> to <c>1</c>
	/// that defaults to <c>0.5</c>.
	/// </summary>
	public static ResourceKey DiagnosticTagColorizerUnnecessaryOpacity { get; } =
		Create(typeof(DiagnosticTagColorizer), nameof(DiagnosticTagColorizerUnnecessaryOpacity));

	/// <summary>
	/// The brush of the line through the text that a diagnostic tags as deprecated; the line takes the color
	/// of the text when no resource defines it.
	/// </summary>
	public static ResourceKey DiagnosticTagColorizerDeprecatedStrikeBrush { get; } =
		Create(typeof(DiagnosticTagColorizer), nameof(DiagnosticTagColorizerDeprecatedStrikeBrush));

	/// <summary>The background of the overview ruler and its minimap, which shows behind the marks.</summary>
	public static ResourceKey OverviewRulerBackground { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerBackground));

	/// <summary>The band that shows the viewport of the editor, in the strip and over the minimap.</summary>
	public static ResourceKey OverviewRulerViewportBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerViewportBrush));

	/// <summary>The mark of a line with an error diagnostic on the overview ruler.</summary>
	public static ResourceKey OverviewRulerErrorBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerErrorBrush));

	/// <summary>The mark of a line with a warning diagnostic on the overview ruler.</summary>
	public static ResourceKey OverviewRulerWarningBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerWarningBrush));

	/// <summary>The mark of a line with an information diagnostic on the overview ruler.</summary>
	public static ResourceKey OverviewRulerInformationBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerInformationBrush));

	/// <summary>The mark of a line with a hint diagnostic on the overview ruler.</summary>
	public static ResourceKey OverviewRulerHintBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerHintBrush));

	/// <summary>The mark of a line with a find match on the overview ruler.</summary>
	public static ResourceKey OverviewRulerFindMatchBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerFindMatchBrush));

	/// <summary>The mark of the caret line on the overview ruler.</summary>
	public static ResourceKey OverviewRulerCaretBrush { get; } = Create(typeof(OverviewRuler), nameof(OverviewRulerCaretBrush));

	/// <summary>The color of the squiggle under an error diagnostic.</summary>
	public static ResourceKey DiagnosticsRendererErrorBrush { get; } = Create(typeof(DiagnosticsRenderer), nameof(DiagnosticsRendererErrorBrush));

	/// <summary>The color of the squiggle under a warning diagnostic.</summary>
	public static ResourceKey DiagnosticsRendererWarningBrush { get; } = Create(typeof(DiagnosticsRenderer), nameof(DiagnosticsRendererWarningBrush));

	/// <summary>The color of the squiggle under an information diagnostic.</summary>
	public static ResourceKey DiagnosticsRendererInformationBrush { get; } =
		Create(typeof(DiagnosticsRenderer), nameof(DiagnosticsRendererInformationBrush));

	/// <summary>The color of the dotted line under a hint diagnostic.</summary>
	public static ResourceKey DiagnosticsRendererHintBrush { get; } = Create(typeof(DiagnosticsRenderer), nameof(DiagnosticsRendererHintBrush));

	/// <summary>The color of an indentation guide.</summary>
	public static ResourceKey IndentationGuideRendererBrush { get; } =
		Create(typeof(IndentationGuideRenderer), nameof(IndentationGuideRendererBrush));

	/// <summary>The color of the indentation guide of the scope that holds the caret.</summary>
	public static ResourceKey IndentationGuideRendererBrushActive { get; } =
		Create(typeof(IndentationGuideRenderer), nameof(IndentationGuideRendererBrushActive));

	/// <summary>The thickness of an indentation guide, as a <c>double</c> in device-independent pixels.</summary>
	public static ResourceKey IndentationGuideRendererThickness { get; } =
		Create(typeof(IndentationGuideRenderer), nameof(IndentationGuideRendererThickness));

	/// <summary>
	/// The thickness of the indentation guide of the scope that holds the caret, as a <c>double</c>
	/// in device-independent pixels.
	/// </summary>
	public static ResourceKey IndentationGuideRendererThicknessActive { get; } =
		Create(typeof(IndentationGuideRenderer), nameof(IndentationGuideRendererThicknessActive));

	/// <summary>
	/// The color of a matched bracket at the outermost nesting depth, which the deeper depths follow in turn.
	/// </summary>
	public static ResourceKey BracketPairColorizerDepth1Brush { get; } =
		Create(typeof(BracketPairColorizer), nameof(BracketPairColorizerDepth1Brush));

	/// <summary>The color of a matched bracket at the second nesting depth.</summary>
	public static ResourceKey BracketPairColorizerDepth2Brush { get; } =
		Create(typeof(BracketPairColorizer), nameof(BracketPairColorizerDepth2Brush));

	/// <summary>
	/// The color of a matched bracket at the third nesting depth, after which the colors repeat from the first.
	/// </summary>
	public static ResourceKey BracketPairColorizerDepth3Brush { get; } =
		Create(typeof(BracketPairColorizer), nameof(BracketPairColorizerDepth3Brush));

	/// <summary>The color of a bracket that has no partner.</summary>
	public static ResourceKey BracketPairColorizerUnmatchedBrush { get; } =
		Create(typeof(BracketPairColorizer), nameof(BracketPairColorizerUnmatchedBrush));

	/// <summary>The background of the bracket at the caret and its partner.</summary>
	public static ResourceKey BracketPairColorizerMatchBrush { get; } = Create(typeof(BracketPairColorizer), nameof(BracketPairColorizerMatchBrush));

	/// <summary>The color of the label inside the box of a marked character.</summary>
	public static ResourceKey CharacterMarkRendererForeground { get; } =
		Create(typeof(CharacterMarkRenderer), nameof(CharacterMarkRendererForeground));

	/// <summary>The fill of the box of a marked character.</summary>
	public static ResourceKey CharacterMarkRendererBackground { get; } =
		Create(typeof(CharacterMarkRenderer), nameof(CharacterMarkRendererBackground));

	/// <summary>The color of the border of the box of a marked character.</summary>
	public static ResourceKey CharacterMarkRendererBorderBrush { get; } =
		Create(typeof(CharacterMarkRenderer), nameof(CharacterMarkRendererBorderBrush));

	/// <summary>The fill of the bookmark icon.</summary>
	public static ResourceKey BookmarkMarginIconBrush { get; } = Create(typeof(BookmarkMargin), nameof(BookmarkMarginIconBrush));

	/// <summary>The fill of the bar that marks a changed line.</summary>
	public static ResourceKey ChangeMarkerMarginMarkerBrush { get; } = Create(typeof(ChangeMarkerMargin), nameof(ChangeMarkerMarginMarkerBrush));

	/// <summary>The fill of the icon of a line-status margin that has no key of its own.</summary>
	public static ResourceKey LineStatusIconMarginIconBrush { get; } =
		Create(typeof(LineStatusIconMarginBase), nameof(LineStatusIconMarginIconBrush));

	/// <summary>The color of the fold chevrons.</summary>
	public static ResourceKey FoldingChevronMarginBrush { get; } = Create(typeof(FoldingChevronMargin), nameof(FoldingChevronMarginBrush));

	/// <summary>
	/// The thickness of the stroke of the fold chevrons, as a <c>double</c> in device-independent pixels.
	/// </summary>
	public static ResourceKey FoldingChevronMarginThickness { get; } = Create(typeof(FoldingChevronMargin), nameof(FoldingChevronMarginThickness));

#if AVALONIA
	/// <summary>
	/// The style class that <see cref="EditorSurface.ApplyStyle"/> adds to an editor, its text area and its text view.
	/// </summary>
	public static string EditorSurfaceStyleClass { get; } = "nickelony-editor-surface";

	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.Editor.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The style of the text editor, a <c>Style</c> that <see cref="EditorSurface.ApplyStyle"/> applies.
	/// </summary>
	/// <remarks>
	/// A host calls <see cref="EditorSurface.ApplyStyle"/> for an editor of its own, because it also starts
	/// the followers that keep the keys that a style cannot hold. A host overrides this key to change the style.
	/// </remarks>
	public static ResourceKey EditorSurfaceStyle { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceStyle));

	/// <summary>
	/// The color of the selected text while Windows runs a high-contrast theme; outside it, the text keeps
	/// the syntax colors.
	/// </summary>
	/// <remarks>
	/// Avalonia keeps the syntax colors under a tint in every variant, so only WPF has this key.
	/// </remarks>
	public static ResourceKey EditorSurfaceSelectionForeground { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceSelectionForeground));

	/// <summary>
	/// The corner radius of the thumb of a scroll bar of the editor, a <c>CornerRadius</c> that defaults to <c>3</c>.
	/// </summary>
	/// <remarks>
	/// Avalonia draws the thumb of its own theme, which shapes itself and has no radius to follow, so only WPF has this key.
	/// </remarks>
	public static ResourceKey EditorSurfaceScrollBarThumbCornerRadius { get; } =
		Create(typeof(EditorSurface), nameof(EditorSurfaceScrollBarThumbCornerRadius));

	/// <summary>
	/// The style of the text area of the editor, a <c>Style</c> whose target type is the text area of the engine.
	/// </summary>
	public static ResourceKey EditorSurfaceTextAreaStyle { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceTextAreaStyle));

	/// <summary>
	/// The style of the text view of the editor, a <c>Style</c> whose target type is the text view of the engine.
	/// </summary>
	public static ResourceKey EditorSurfaceTextViewStyle { get; } = Create(typeof(EditorSurface), nameof(EditorSurfaceTextViewStyle));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Editor.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.CodeKit.Editor.Wpf;component/Themes/Dark.xaml");

	/// <summary>
	/// The style of a push button of the find bar (find next, close, replace, replace all, and the buttons inside the boxes), a <c>Style</c> whose target type is
	/// <c>Button</c>.
	/// </summary>
	/// <remarks>
	/// The default style is flat and square. A host that has a button style of its own for the toolbars of its application maps this key to it, so the bar looks like
	/// the rest of the application and never draws a rounded corner of its own. The template of the bar sets the size and the margin of each part and the padding of each button and box, so
	/// the height, the minimum width and the padding of a mapped style change the look of a button and never the layout of a row. The same holds for the styles of
	/// the other keys of the bar that name a part.
	/// </remarks>
	public static ResourceKey FindBarButtonStyle { get; } = Create(typeof(FindBar), nameof(FindBarButtonStyle));

	/// <summary>
	/// The style of a switch of the find bar (match case, whole word, regular expression, preserve case, and the chevron of the replace row), a <c>Style</c>
	/// whose target type is <c>ToggleButton</c>.
	/// </summary>
	/// <remarks>The default style is flat and square; a checked switch takes the colors of <see cref="FindBarToggleBackgroundChecked"/>.</remarks>
	public static ResourceKey FindBarToggleButtonStyle { get; } = Create(typeof(FindBar), nameof(FindBarToggleButtonStyle));

	/// <summary>The style of the boxes of the find bar, a <c>Style</c> whose target type is <c>TextBox</c>.</summary>
	/// <remarks>
	/// The frame around a box draws its border and its focus, so the style of the box itself has none. The default style is square and transparent over the frame.
	/// </remarks>
	public static ResourceKey FindBarInputStyle { get; } = Create(typeof(FindBar), nameof(FindBarInputStyle));

	/// <summary>The style of the list of scopes of the find bar, a <c>Style</c> whose target type is <c>ComboBox</c>.</summary>
	public static ResourceKey FindBarComboBoxStyle { get; } = Create(typeof(FindBar), nameof(FindBarComboBoxStyle));

	/// <summary>
	/// The style of the arrow of the split button of the find bar, which opens the menu of find next, find previous and find all, a <c>Style</c> whose target type
	/// is <c>Button</c>.
	/// </summary>
	/// <remarks>The main part of the split button takes <see cref="FindBarButtonStyle"/>.</remarks>
	public static ResourceKey FindBarSplitButtonStyle { get; } = Create(typeof(FindBar), nameof(FindBarSplitButtonStyle));

#endif // AVALONIA

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself. A base type lends the key its name without
	// the suffix Base, so a host never meets the name of a base class in a key.
	private static ResourceKey Create(Type owner, string id)
	{
		string prefix = owner.Name.EndsWith("Base", StringComparison.Ordinal) ? owner.Name[..^"Base".Length] : owner.Name;

		if (!id.StartsWith(prefix, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{prefix}'.", nameof(id));

#if AVALONIA
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIA
	}
}
