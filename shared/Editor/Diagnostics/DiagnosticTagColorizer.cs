using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>
/// Fades the text that a diagnostic tags as unnecessary and strikes through the text that it tags as deprecated.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="SetSpans"/> anchors each tagged span to the document the view shows, so the edits made
/// after it move it until the next <see cref="SetSpans"/> replaces the set. A document replaced in the view draws
/// nothing until then, and text that several spans tag the same way fades once.
/// </description>
/// </item>
/// <item>
/// <description>
/// The fade scales the opacity of the foreground
/// that the text already has, by <see cref="EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity"/>.
/// A brush that is not a solid color keeps its look where the engine cannot scale it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The strike takes <see cref="EditorResourceKeys.DiagnosticTagColorizerDeprecatedStrikeBrush"/> and replaces
/// any other decoration of the text.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colorizer resolves the resources through the text view and redraws it when one changes, so an override
/// or a variant switch reaches the next pass.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="SetSpans"/> moves the colorizer behind the other line transformers of the view,
/// because one that runs later sets the foreground again.
/// </description>
/// </item>
/// <item>
/// <description>
/// The host adds the colorizer to the line transformers of the text view and removes it before the view is torn down.
/// </description>
/// </item>
/// <item>
/// <description>The colorizer is single-threaded, so call its members from the thread that owns the view.</description>
/// </item>
/// <item>
/// <description>
/// <c>DiagnosticsControllerFactory</c> adds the colorizer to the view it underlines and sets the spans.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colorizer has no <c>Dispose</c>, so its host or its factory adds it to the text view and removes it.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DiagnosticTagColorizer : DocumentColorizingTransformer
{
	private const double DefaultUnnecessaryOpacity = 0.5;

	// A resource cannot be null, so this brush stands for "no resource defines the strike brush" and is never drawn.
	private static readonly Brush s_unsetStrikeBrush = new ArgbColor(A: 0, R: 0, G: 0, B: 0).ToBrush();

	private readonly TextView _textView;

	// The resources, which a host may define and no theme does; the sources hold the value that a pass reads.
	private readonly ThemeResourceSource<double> _opacitySource;
	private readonly ThemeResourceSource<Brush> _strikeSource;

	// The boundaries of the tagged runs of one line, reused across lines because a pass runs on one thread.
	private readonly List<int> _boundaries = [];

	// The faded form of each brush the text carried, for the opacity it was built for; a pass that finds the opacity changed starts a new table.
	private double _fadedOpacity = double.NaN;
	private ConditionalWeakTable<Brush, Brush> _fadedBrushes = [];

	// The document the spans are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<TagSegment>? _segments;

	/// <param name="textView">
	/// The text view that is redrawn when the spans change, and whose resources the colorizer reads.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DiagnosticTagColorizer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_opacitySource = new ThemeResourceSource<double>(
			textView,
			EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity,
			DefaultUnnecessaryOpacity
		);

		_strikeSource = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiagnosticTagColorizerDeprecatedStrikeBrush, s_unsetStrikeBrush);

		_opacitySource.Changed += (_, _) => _textView.Redraw();
		_strikeSource.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>Replaces the tagged text with the tagged spans of a set and redraws the view.</summary>
	/// <param name="spans">
	/// The spans of the diagnostics; the colorizer keeps the ones that carry a tag, and an empty list changes
	/// no text.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="spans"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// Each range is clamped to the document, and a range that is empty after the clamp changes no text.
	/// </remarks>
	public void SetSpans(IReadOnlyList<DiagnosticSpan> spans)
	{
		ArgumentNullException.ThrowIfNull(spans);

		_textView.Dispatcher.VerifyAccess();

		TextDocument? document = _textView.Document;
		TextSegmentCollection<TagSegment>? anchored = null;

		if (document is not null)
		{
			foreach (DiagnosticSpan span in spans)
			{
				if (span.Tags == DiagnosticTags.None)
					continue;

				int startOffset = Math.Min(span.Range.Offset, document.TextLength);
				int endOffset = Math.Min(span.Range.EndOffset, document.TextLength);

				anchored ??= new TextSegmentCollection<TagSegment>(document);
				anchored.Add(new TagSegment(span.Tags) { StartOffset = startOffset, EndOffset = endOffset });
			}
		}

		bool changed = _segments is not null || anchored is not null;

		_document = document;
		_segments = anchored;

		if (!changed)
			return;

		MoveToEnd();
		_textView.Redraw();
	}

	/// <summary>Removes every tagged text and redraws the view.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	public void ClearSpans()
	{
		_textView.Dispatcher.VerifyAccess();

		if (_segments is null)
			return;

		_segments = null;
		_document = null;

		_textView.Redraw();
	}

	/// <inheritdoc/>
	protected override void ColorizeLine(DocumentLine line)
	{
		// The common case of a document without tagged text must not pay a lookup per rendered line.
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(CurrentContext.Document, _document))
			return;

		_boundaries.Clear();

		foreach (TagSegment segment in _segments.FindOverlappingSegments(line.Offset, line.Length))
		{
			// A segment that spans lines is drawn on each of them, clipped to the line.
			int startOffset = Math.Max(segment.StartOffset, line.Offset);
			int endOffset = Math.Min(segment.EndOffset, line.EndOffset);

			if (endOffset <= startOffset)
				continue;

			_boundaries.Add(startOffset);
			_boundaries.Add(endOffset);
		}

		if (_boundaries.Count == 0)
			return;

		_boundaries.Sort();

		// The boundaries cut the line into runs that no span starts or ends inside, and each run takes the tags of every span that covers it,
		// so two diagnostics on one range fade the text once instead of twice.
		double opacity = ResolveUnnecessaryOpacity();
		TextDecorationCollection? strike = null;

		for (int index = 0; index < _boundaries.Count - 1; index++)
		{
			int runStart = _boundaries[index];
			int runEnd = _boundaries[index + 1];

			if (runEnd <= runStart)
				continue;

			DiagnosticTags tags = TagsCovering(_segments, runStart, runEnd);

			if (tags == DiagnosticTags.None)
				continue;

			if (tags.HasFlag(DiagnosticTags.Deprecated))
				strike ??= DiagnosticTagSeam.CreateStrike(ReferenceEquals(_strikeSource.Value, s_unsetStrikeBrush) ? null : _strikeSource.Value);

			ChangeLinePart(runStart, runEnd, element => ApplyTags(element, tags, opacity, strike));
		}
	}

	private static DiagnosticTags TagsCovering(TextSegmentCollection<TagSegment> segments, int runStart, int runEnd)
	{
		DiagnosticTags tags = DiagnosticTags.None;

		foreach (TagSegment segment in segments.FindOverlappingSegments(runStart, runEnd - runStart))
		{
			if (segment.StartOffset <= runStart && segment.EndOffset >= runEnd)
				tags |= segment.Tags;
		}

		return tags;
	}

	// A transformer that another view feature added later sets the foreground again, so a colorizer in the list moves behind it and fades last.
	private void MoveToEnd()
	{
		IList<IVisualLineTransformer> transformers = _textView.LineTransformers;
		int index = transformers.IndexOf(this);

		if (index < 0 || index == transformers.Count - 1)
			return;

		transformers.RemoveAt(index);
		transformers.Add(this);
	}

	private void ApplyTags(VisualLineElement element, DiagnosticTags tags, double opacity, TextDecorationCollection? strike)
	{
		VisualLineElementTextRunProperties properties = element.TextRunProperties;

		if (tags.HasFlag(DiagnosticTags.Unnecessary) && properties.ForegroundBrush is { } foreground)
			properties.SetForegroundBrush(Fade(foreground, opacity));

		if (tags.HasFlag(DiagnosticTags.Deprecated) && strike is not null)
			properties.SetTextDecorations(strike);
	}

	private Brush Fade(Brush brush, double opacity)
	{
		// The table holds the faded form of one opacity, so a changed opacity starts again.
		if (_fadedOpacity != opacity)
		{
			_fadedOpacity = opacity;
			_fadedBrushes = [];
		}

		return _fadedBrushes.GetValue(brush, original => DiagnosticTagSeam.Fade(original, opacity));
	}

	private double ResolveUnnecessaryOpacity() => _opacitySource.Value is >= 0.0 and <= 1.0 and var opacity ? opacity : DefaultUnnecessaryOpacity;

	/// <summary>
	/// The anchored span of one tagged diagnostic, whose offsets the collection moves with the edits of its document.
	/// </summary>
	private sealed class TagSegment(DiagnosticTags tags) : TextSegment
	{
		internal DiagnosticTags Tags { get; } = tags;
	}
}
