using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Overview;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Overview;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Wires the overview ruler and the code minimap of <c>Nickelony.CodeKit.Editor</c> to one editor and to the features
/// of its session.
/// </summary>
internal sealed class SampleOverview
{
	private readonly SampleLineStatus _lineStatus;
	private readonly SampleSearch _search;

	private DiagnosticsController? _diagnostics;

	/// <param name="editor">The editor the ruler shows and scrolls.</param>
	/// <param name="theme">The look of the ruler.</param>
	/// <param name="lineStatus">Supplies the changed and the bookmarked lines.</param>
	/// <param name="search">Supplies the find matches.</param>
	internal SampleOverview(TextEditor editor, SampleTheme theme, SampleLineStatus lineStatus, SampleSearch search)
	{
		_lineStatus = lineStatus;
		_search = search;

		// The sample shows the minimap, which the library leaves off until a host asks for it.
		Ruler = new OverviewRuler(editor) { IsMinimapShown = true };

		ApplyTheme(theme);
	}

	/// <summary>The ruler, which the window puts beside the editor.</summary>
	internal OverviewRuler Ruler { get; }

	/// <summary>
	/// Gives the marks of the tracks the colors of the syntax theme, which has no resource keys, so the tracks take
	/// fixed brushes and the sample adds them again when the theme changes.
	/// </summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		Ruler.FindController = _search.Bar.Controller;
		Ruler.ClearTracks();

		Ruler.AddTrack(_lineStatus.ChangeSource, theme.Keyword.ToBrush());
		Ruler.AddTrack(_lineStatus.BookmarkSource, theme.Function.ToBrush());
	}

	/// <summary>
	/// Marks the diagnostics of a controller, in place of those of the controller it followed before.
	/// </summary>
	/// <param name="diagnostics">
	/// The controller of the language session, or <see langword="null"/> when the session has none.
	/// </param>
	internal void FollowDiagnostics(DiagnosticsController? diagnostics)
	{
		if (_diagnostics is not null)
			_diagnostics.Changed -= HandleDiagnosticsChanged;

		_diagnostics = diagnostics;

		if (diagnostics is not null)
			diagnostics.Changed += HandleDiagnosticsChanged;

		HandleDiagnosticsChanged(this, EventArgs.Empty);
	}

	/// <summary>
	/// Colors the minimap with the tokens of a highlighter, or paints it in one color for a highlighter that has none.
	/// </summary>
	/// <param name="highlighter">
	/// The highlighter of the editor, or <see langword="null"/> when the document has none.
	/// </param>
	internal void FollowColors(ISampleHighlighter? highlighter) => Ruler.ColorSource = (highlighter as TextMateHighlighter)?.ColorSource;

	private void HandleDiagnosticsChanged(object? sender, EventArgs e) =>
		Ruler.SetDiagnostics(DiagnosticSpanConversion.ToSpans(_diagnostics?.Current ?? []));
}
