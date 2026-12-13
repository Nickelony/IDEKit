using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.Editor.Overview;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using ResourceKey = string;

namespace Nickelony.CodeKit.Editor.Avalonia.Overview;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.Editor.Wpf.Overview;

#endif // AVALONIA

/// <summary>
/// A strip beside an editor that shows the whole document, with marks for diagnostics, find matches,
/// the caret line, line-status tracks, a viewport band and an optional code minimap.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The host places the ruler in a column beside the editor, because neither engine has a margin collection
/// to the right of the text. The ruler is as wide as its content: a narrow strip of marks, and the minimap in front
/// of it when <see cref="IsMinimapShown"/> is set, which it is not by default.
/// </description>
/// </item>
/// <item>
/// <description>
/// A mark sits at the fraction of the document that its line has, measured by the visual top of the line
/// in the text view, so folded and wrapped lines need no rule of their own.
/// </description>
/// </item>
/// <item>
/// <description>
/// The strip has three lanes: line-status tracks on the left, find matches in the middle, and diagnostics on the right.
/// The caret line spans the full width of the strip.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colors of the ruler are the keys of <see cref="EditorResourceKeys"/> that start with <c>OverviewRuler</c>,
/// which the ruler resolves through itself, so a switch of the theme variant repaints it. A brush that the host assigns
/// to a property outranks its key, and assigning <see langword="null"/> returns to the key.
/// </description>
/// </item>
/// <item>
/// <description>
/// A minimap shows one line of the document as one block row, colored from <see cref="ColorSource"/>, and its window
/// follows the scroll of the editor proportionally.
/// </description>
/// </item>
/// <item>
/// <description>
/// The minimap paints only the rows that a scroll, an edit or a recolor touched. A document longer
/// than <see cref="MinimapOptions.MaxColoredLines"/> paints in one color.
/// </description>
/// </item>
/// <item><description>A click or a drag scrolls the editor.</description></item>
/// <item>
/// <description>
/// The ruler subscribes to the editor and lives as long as it. The members run on the thread that owns the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// The ruler is not <see cref="IDisposable"/>, as the margins of the package are not. A source that outlives the editor,
/// such as a color source or a find controller that the host keeps, holds the ruler through its events, so before the host
/// drops the ruler it sets <see cref="ColorSource"/> and <see cref="FindController"/> to <see langword="null"/> and calls
/// <see cref="ClearTracks"/>. The setters and <see cref="ClearTracks"/> already unsubscribe from what they held.
/// </description>
/// </item>
/// </list>
/// </remarks>
public partial class OverviewRuler
{
	private const double MinMarkHeight = 2.0;
	private const double StripWidth = 14.0;
	private const double MinBandHeight = 6.0;

	// The share of the width that the editor and the ruler take together that the minimap may use, so a narrow editor
	// keeps its text.
	private const double MaxMinimapShare = 0.25;

	// The most that a minimap in Fill size spaces out the lines of a short document, so a few lines do not spread over the whole height.
	private const int MaxLineStretch = 4;

	// The fewest minimap pixels worth painting; a narrower share hides the minimap.
	private const int MinMinimapWidth = 24;

	// How far under a whole number of lines a quotient of heights may fall and still count as that number.
	private const double FitTolerance = 1e-9;

	private static readonly Brush s_fallbackBackground = new ArgbColor(A: 0x20, R: 0x80, G: 0x80, B: 0x80).ToBrush();
	private static readonly Brush s_fallbackViewportBrush = new ArgbColor(A: 0x38, R: 0x80, G: 0x80, B: 0x80).ToBrush();
	private static readonly Brush s_fallbackErrorBrush = new ArgbColor(A: 0xFF, R: 0xDC, G: 0x4C, B: 0x3C).ToBrush();
	private static readonly Brush s_fallbackWarningBrush = new ArgbColor(A: 0xFF, R: 0xE2, G: 0xA5, B: 0x2C).ToBrush();
	private static readonly Brush s_fallbackInformationBrush = new ArgbColor(A: 0xFF, R: 0x58, G: 0xAA, B: 0xFF).ToBrush();
	private static readonly Brush s_fallbackHintBrush = new ArgbColor(A: 0xFF, R: 0xA6, G: 0xA6, B: 0xA6).ToBrush();
	private static readonly Brush s_fallbackFindMatchBrush = new ArgbColor(A: 0xFF, R: 0xF5, G: 0x82, B: 0x20).ToBrush();
	private static readonly Brush s_fallbackCaretBrush = new ArgbColor(A: 0xFF, R: 0x96, G: 0x96, B: 0x96).ToBrush();
	private static readonly Brush s_fallbackTrackBrush = new ArgbColor(A: 0xFF, R: 0x96, G: 0x96, B: 0x96).ToBrush();

	private readonly TextEditor _editor;

	// The brushes of the keys, and the brushes that the host assigned, which outrank them.
	private readonly ThemeResourceSource<Brush> _backgroundSource;
	private readonly ThemeResourceSource<Brush> _viewportSource;
	private readonly ThemeResourceSource<Brush> _errorSource;
	private readonly ThemeResourceSource<Brush> _warningSource;
	private readonly ThemeResourceSource<Brush> _informationSource;
	private readonly ThemeResourceSource<Brush> _hintSource;
	private readonly ThemeResourceSource<Brush> _findMatchSource;
	private readonly ThemeResourceSource<Brush> _caretSource;

	private Brush? _background;
	private Brush? _viewportBrush;
	private Brush? _errorBrush;
	private Brush? _warningBrush;
	private Brush? _informationBrush;
	private Brush? _hintBrush;
	private Brush? _findMatchBrush;
	private Brush? _caretBrush;

	private readonly List<LineStatusTrack> _tracks = [];
	private readonly Dictionary<ILineStatusSource, EventHandler> _notifyingHandlers = [];

	private MinimapOptions _minimapOptions = MinimapOptions.Default;
	private MinimapSurface _surface = new(MinimapOptions.Default);
	private ILineColorSource? _colorSource;
	private FindController? _findController;
	private IReadOnlyList<DiagnosticSpan> _diagnostics = [];
	private bool _isMinimapShown;
	private double _minimapWidth = MinimapOptions.Default.Width;
	private TextDocument? _document;
	private int _lastLineCount;

	// The line numbers of the diagnostics and the find matches, which a change of their source or of the text discards.
	private IReadOnlyDictionary<DiagnosticSeverity, List<int>>? _diagnosticLineNumbers;
	private List<int>? _findLineNumbers;

	// The bands of the find matches and of each severity of diagnostics at the geometry they were mapped for. A bump of the version, which a
	// change of a source, of the matches, of the diagnostics or of the text makes, discards them all.
	private readonly MarkBandCache _findBands = new();
	private readonly Dictionary<DiagnosticSeverity, MarkBandCache> _diagnosticBands = [];

	private int _marksVersion;

	// The pixels of the minimap rows that a render copies into the bitmap, kept between renders so a scroll step allocates nothing.
	private uint[] _rowBuffer = [];

	// The distance from the top of the minimap slider to the pointer while a drag runs, kept from the press.
	private double? _dragGrabOffset;

	// Whether a press on the minimap only scrolled to a line and starts no drag, so the moves that follow scroll nothing until the release.
	private bool _isRevealOnly;

	// Whether the pointer is over the minimap, which a minimap that shows its slider only then reads.
	private bool _isPointerOverMinimap;

	// The slider of the last minimap frame, which a press tests and a drag sizes its travel by.
	private OverviewBand _minimapSlider;

	/// <param name="editor">The editor the ruler shows and scrolls.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public OverviewRuler(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;

		_backgroundSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerBackground, s_fallbackBackground);
		_viewportSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerViewportBrush, s_fallbackViewportBrush);
		_errorSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerErrorBrush, s_fallbackErrorBrush);
		_warningSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerWarningBrush, s_fallbackWarningBrush);
		_informationSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerInformationBrush, s_fallbackInformationBrush);
		_hintSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerHintBrush, s_fallbackHintBrush);
		_findMatchSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerFindMatchBrush, s_fallbackFindMatchBrush);
		_caretSource = new ThemeResourceSource<Brush>(this, EditorResourceKeys.OverviewRulerCaretBrush, s_fallbackCaretBrush);

		foreach (
			ThemeResourceSource<Brush> source in new[]
			{
				_backgroundSource,
				_viewportSource,
				_errorSource,
				_warningSource,
				_informationSource,
				_hintSource,
				_findMatchSource,
				_caretSource,
			}
		)
		{
			source.Changed += (_, _) => RequestRender();
		}

		TextView textView = editor.TextArea.TextView;

		textView.ScrollOffsetChanged += (_, _) => RequestRender();
		textView.VisualLinesChanged += (_, _) => RequestRender();
		editor.TextArea.Caret.PositionChanged += (_, _) => RequestRender();
		editor.DocumentChanged += (_, _) => HandleDocumentSwapped();

		// The minimap shrinks with the host, which the editor and the ruler share, so either one resizing may change it.
		editor.SizeChanged += (_, _) => UpdateMinimapWidth();
		SizeChanged += (_, _) => UpdateMinimapWidth();

		InitializeVisual();
		HandleDocumentSwapped();
		UpdateMinimapWidth();
	}

	/// <summary>The brush behind the ruler and the minimap; a transparent brush paints none.</summary>
	/// <remarks>
	/// The getter
	/// returns the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerBackground"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush Background
	{
		get => _background ?? _backgroundSource.Value;
		set => Assign(out _background, value);
	}

	/// <summary>
	/// The brush of the band that shows the viewport of the editor, in the strip and over the minimap.
	/// </summary>
	/// <remarks>
	/// The getter returns
	/// the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerViewportBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush ViewportBrush
	{
		get => _viewportBrush ?? _viewportSource.Value;
		set => Assign(out _viewportBrush, value);
	}

	/// <summary>The brush of the marks of error diagnostics.</summary>
	/// <remarks>
	/// The getter
	/// returns the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerErrorBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush ErrorBrush
	{
		get => _errorBrush ?? _errorSource.Value;
		set => Assign(out _errorBrush, value);
	}

	/// <summary>The brush of the marks of warning diagnostics.</summary>
	/// <remarks>
	/// The getter
	/// returns the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerWarningBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush WarningBrush
	{
		get => _warningBrush ?? _warningSource.Value;
		set => Assign(out _warningBrush, value);
	}

	/// <summary>The brush of the marks of information diagnostics.</summary>
	/// <remarks>
	/// The getter returns
	/// the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerInformationBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush InformationBrush
	{
		get => _informationBrush ?? _informationSource.Value;
		set => Assign(out _informationBrush, value);
	}

	/// <summary>The brush of the marks of hint diagnostics.</summary>
	/// <remarks>
	/// The getter
	/// returns the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerHintBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush HintBrush
	{
		get => _hintBrush ?? _hintSource.Value;
		set => Assign(out _hintBrush, value);
	}

	/// <summary>The brush of the marks of find matches.</summary>
	/// <remarks>
	/// The getter returns
	/// the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerFindMatchBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush FindMatchBrush
	{
		get => _findMatchBrush ?? _findMatchSource.Value;
		set => Assign(out _findMatchBrush, value);
	}

	/// <summary>The brush of the mark of the caret line.</summary>
	/// <remarks>
	/// The getter
	/// returns the brush the host assigned, or the brush of <see cref="EditorResourceKeys.OverviewRulerCaretBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush CaretBrush
	{
		get => _caretBrush ?? _caretSource.Value;
		set => Assign(out _caretBrush, value);
	}

	/// <summary>
	/// Whether the code minimap shows in front of the strip of marks; the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The minimap takes at most a quarter of the width that the editor and the ruler share, so a narrow editor
	/// keeps its text: the minimap shows fewer columns of each line, and it hides when too few are left, unless
	/// <see cref="MinimapOptions.Visibility"/> is <see cref="MinimapVisibilityMode.Always"/>.
	/// </remarks>
	public bool IsMinimapShown
	{
		get => _isMinimapShown;
		set
		{
			if (value == _isMinimapShown)
				return;

			_isMinimapShown = value;

			UpdateMinimapWidth();
			_surface.InvalidateAll();
			RequestMeasure();
		}
	}

	/// <summary>The scale and the cost bounds of the minimap.</summary>
	/// <exception cref="ArgumentNullException">The assigned options are <see langword="null"/>.</exception>
	public MinimapOptions MinimapOptions
	{
		get => _minimapOptions;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_minimapOptions = value;
			_surface = new MinimapSurface(value);
			_rowBuffer = [];

			UpdateMinimapWidth();
			ReleaseBitmap();
			RequestMeasure();
		}
	}

	/// <summary>
	/// The source of the colors of the minimap, such as a syntax highlighter; without one the minimap paints
	/// in its plain color.
	/// </summary>
	public ILineColorSource? ColorSource
	{
		get => _colorSource;
		set
		{
			if (ReferenceEquals(value, _colorSource))
				return;

			if (_colorSource is not null)
				_colorSource.LineColorsChanged -= HandleColorsChanged;

			_colorSource = value;

			if (value is not null)
				value.LineColorsChanged += HandleColorsChanged;

			_surface.InvalidateAll();
			RequestRender();
		}
	}

	/// <summary>
	/// The find controller whose matches the middle lane marks, or <see langword="null"/> to mark none.
	/// </summary>
	public FindController? FindController
	{
		get => _findController;
		set
		{
			if (ReferenceEquals(value, _findController))
				return;

			if (_findController is not null)
				_findController.Changed -= HandleFindControllerChanged;

			_findController = value;
			_findLineNumbers = null;

			DiscardBands();

			if (value is not null)
				value.Changed += HandleFindControllerChanged;

			RequestRender();
		}
	}

	/// <summary>Replaces the diagnostics the right lane marks.</summary>
	/// <param name="spans">
	/// The diagnostic spans of the document as it is now, the list the host also gives a diagnostics renderer.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="spans"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The ruler copies the list and reads the lines of the spans from the document when it draws, so a host applies
	/// the spans again after the text changed enough to move them.
	/// </remarks>
	public void SetDiagnostics(IReadOnlyList<DiagnosticSpan> spans)
	{
		ArgumentNullException.ThrowIfNull(spans);

		_diagnostics = [.. spans];
		_diagnosticLineNumbers = null;

		DiscardBands();
		RequestRender();
	}

	/// <summary>Adds a track that marks the lines of a source in the left lane.</summary>
	/// <param name="source">
	/// The source whose marked lines the track draws; the change and bookmark trackers are such sources.
	/// </param>
	/// <param name="brush">The brush of the marks; it stays as it is when the theme changes.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="brush"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A source that raises <see cref="IChangeNotificationSource.Changed"/> redraws the ruler on its own, and the ruler
	/// reads its lines again only after it raised the event or the text changed. The ruler reads any other source
	/// on every render.
	/// </para>
	/// <para>
	/// A brush that follows the theme comes from <see cref="AddTrack(ILineStatusSource, ResourceKey, Brush?)"/>.
	/// </para>
	/// </remarks>
	public void AddTrack(ILineStatusSource source, Brush brush)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(brush);

		AttachTrack(new LineStatusTrack(source, FixedBrush: brush, BrushSource: null));
	}

	/// <summary>
	/// Adds a track that marks the lines of a source in the left lane with the brush of a theme resource,
	/// which a switch of the theme variant repaints.
	/// </summary>
	/// <param name="source">
	/// The source whose marked lines the track draws; the change and bookmark trackers are such sources.
	/// </param>
	/// <param name="brushKey">
	/// The key of the brush resource, such as a key of <see cref="EditorResourceKeys"/> or one of the host. The ruler
	/// resolves it through itself, as it does for <see cref="ErrorBrush"/> and the other brushes of its keys,
	/// so the ruler needs a place in the visual tree of the theme.
	/// </param>
	/// <param name="fallbackBrush">
	/// The brush while no resource of that type answers the key; <see langword="null"/> uses a neutral gray.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="brushKey"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="ClearTracks"/> removes the track like any other, and the notification rules of
	/// <see cref="AddTrack(ILineStatusSource, Brush)"/> hold for its source.
	/// </remarks>
	public void AddTrack(ILineStatusSource source, ResourceKey brushKey, Brush? fallbackBrush = null)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(brushKey);

		var brushSource = new ThemeResourceSource<Brush>(this, brushKey, fallbackBrush ?? s_fallbackTrackBrush);

		brushSource.Changed += (_, _) => RequestRender();

		AttachTrack(new LineStatusTrack(source, FixedBrush: null, BrushSource: brushSource));
	}

	private void AttachTrack(LineStatusTrack track)
	{
		ILineStatusSource source = track.Source;

		_tracks.Add(track);

		if (source is IChangeNotificationSource notifying && !_notifyingHandlers.ContainsKey(source))
		{
			void Handler(object? sender, EventArgs e)
			{
				DiscardBands();
				PostRender();
			}

			_notifyingHandlers.Add(source, Handler);
			notifying.Changed += Handler;
		}

		RequestRender();
	}

	/// <summary>Removes every track, so a host that recolors its tracks with fixed brushes adds them again.</summary>
	/// <remarks>
	/// The ruler stops listening to <see cref="IChangeNotificationSource.Changed"/> of the removed sources,
	/// so a removed source no longer keeps the ruler reachable.
	/// </remarks>
	public void ClearTracks()
	{
		foreach ((ILineStatusSource source, EventHandler handler) in _notifyingHandlers)
			((IChangeNotificationSource)source).Changed -= handler;

		_notifyingHandlers.Clear();
		_tracks.Clear();

		RequestRender();
	}

	/// <summary>The marks and the geometry of the minimap that one render pass draws.</summary>
	internal sealed class RulerFrame
	{
		internal List<RulerMark> Marks { get; } = [];

		internal OverviewBand Viewport { get; set; }

		internal double StripLeft { get; set; }

		internal double MinimapWidth { get; set; }

		internal OverviewBand MinimapSlider { get; set; }

		internal bool ShowsMinimapSlider { get; set; }

		internal bool ShowsMinimap { get; set; }
	}

	internal readonly record struct RulerMark(OverviewBand Band, int Lane, Brush Brush);

	/// <summary>
	/// The lines of one track; a source that notifies its changes keeps its bands in <see cref="Bands"/>
	/// between renders.
	/// </summary>
	private sealed record LineStatusTrack(ILineStatusSource Source, Brush? FixedBrush, ThemeResourceSource<Brush>? BrushSource)
	{
		internal MarkBandCache Bands { get; } = new();

		// The fixed brush of the host, or the brush that the key of the track resolves to now.
		internal Brush Brush => FixedBrush ?? BrushSource?.Value ?? s_fallbackTrackBrush;
	}

	/// <summary>
	/// The bands that one source of marks maps to at the geometry of one frame, kept while nothing that moves a mark
	/// has happened.
	/// </summary>
	private sealed class MarkBandCache
	{
		private IReadOnlyList<OverviewBand> _bands = [];
		private bool _isFilled;

		private int _version;
		private int _lineCount;

		private double _height;
		private double _documentHeight;

		internal IReadOnlyList<OverviewBand> Get(
			int version,
			int lineCount,
			double documentHeight,
			double height,
			Func<IReadOnlyList<OverviewBand>> map
		)
		{
			if (_isFilled && _version == version && _lineCount == lineCount && _documentHeight == documentHeight && _height == height)
				return _bands;

			_bands = map();
			_isFilled = true;
			_version = version;
			_lineCount = lineCount;
			_documentHeight = documentHeight;
			_height = height;

			return _bands;
		}
	}

	private TextView TextView => _editor.TextArea.TextView;

	private void Assign(out Brush? field, Brush? value)
	{
		field = value;
		RequestRender();
	}

	/// <summary>Whether the minimap paints: it is shown, and the editor leaves it room.</summary>
	private bool MinimapVisible => _isMinimapShown && _minimapWidth > 0;

	/// <summary>The width the ruler takes: the strip, and the minimap in front of it when it shows.</summary>
	private double ContentWidth => StripWidth + (MinimapVisible ? _minimapWidth : 0);

	/// <summary>
	/// Returns how many device-independent pixels of width the minimap takes in a host, which the editor and the ruler
	/// fill together.
	/// </summary>
	/// <param name="hostWidth">
	/// The width the editor and the ruler take together; zero or less when not yet laid out.
	/// </param>
	/// <param name="maxWidth">The pixels the minimap paints at most.</param>
	/// <param name="visibility">Whether a host that leaves too few pixels hides the minimap.</param>
	/// <returns>
	/// <paramref name="maxWidth"/> when the host has no width yet or is wide, a smaller width in a narrow host,
	/// and zero when the host leaves too few pixels to paint and <paramref name="visibility"/> lets the minimap hide.
	/// </returns>
	internal static double GetMinimapWidth(double hostWidth, double maxWidth, MinimapVisibilityMode visibility = MinimapVisibilityMode.Automatic)
	{
		if (!double.IsFinite(hostWidth) || hostWidth <= 0.0)
			return maxWidth;

		int room = (int)(hostWidth * MaxMinimapShare) - (int)StripWidth;
		double width = Math.Min(maxWidth, room);
		double fewest = Math.Min(MinMinimapWidth, maxWidth);

		if (width >= fewest)
			return width;

		// A minimap that stays takes the fewest pixels, and never more than the host leaves beside the strip.
		return visibility is MinimapVisibilityMode.Always ? Math.Max(1.0, Math.Min(fewest, (int)hostWidth - (int)StripWidth)) : 0.0;
	}

	private void UpdateMinimapWidth()
	{
		double width = GetMinimapWidth(HostWidth, _minimapOptions.Width, _minimapOptions.Visibility);

		if (width == _minimapWidth)
			return;

		_minimapWidth = width;

		if (_isMinimapShown)
			RequestMeasure();
	}

	internal RulerFrame BuildFrame(double height)
	{
		var frame = new RulerFrame
		{
			StripLeft = MinimapVisible ? _minimapWidth : 0.0,
			ShowsMinimap = MinimapVisible,
			ShowsMinimapSlider = _minimapOptions.SliderVisibility is MinimapSliderVisibilityMode.Always || _isPointerOverMinimap || IsDragging,
		};

		TextView textView = TextView;
		TextDocument? document = textView.Document;

		if (document is null || height <= 0.0)
			return frame;

		double documentHeight = textView.DocumentHeight;
		double viewportHeight = ViewportHeight;
		double scrollOffset = textView.ScrollOffset.Y;

		int lineCount = document.LineCount;

		frame.Viewport = OverviewRulerOperations.GetViewportBand(scrollOffset, viewportHeight, documentHeight, rulerHeight: height, MinBandHeight);

		int version = Volatile.Read(ref _marksVersion);

		// A track whose source does not notify its changes is read on every render, because the ruler cannot know when its lines moved.
		foreach (LineStatusTrack track in _tracks)
		{
			IReadOnlyList<OverviewBand> bands =
				track.Source is IChangeNotificationSource
					? track.Bands.Get(
						version,
						lineCount,
						documentHeight,
						height,
						map: () => MapMarks(lineNumbers: track.Source.GetMarkedLineNumbers(), lineCount, documentHeight, height)
					)
					: MapMarks(lineNumbers: track.Source.GetMarkedLineNumbers(), lineCount, documentHeight, height);

			AddBands(frame, bands, lane: 0, brush: track.Brush);
		}

		if (_findController is not null)
		{
			AddBands(
				frame,

				bands: _findBands.Get(
					version,
					lineCount,
					documentHeight,
					height,
					map: () => MapMarks(lineNumbers: GetFindLineNumbers(document), lineCount, documentHeight, height)
				),

				lane: 1,
				brush: FindMatchBrush
			);
		}

		IReadOnlyDictionary<DiagnosticSeverity, List<int>> diagnostics = GetDiagnosticLineNumbers(document);

		AddDiagnosticBands(frame, severity: DiagnosticSeverity.Hint, diagnostics, brush: HintBrush, version, lineCount, documentHeight, height);

		AddDiagnosticBands(
			frame,
			severity: DiagnosticSeverity.Information,
			diagnostics,
			brush: InformationBrush,
			version,
			lineCount,
			documentHeight,
			height
		);

		AddDiagnosticBands(frame, severity: DiagnosticSeverity.Warning, diagnostics, brush: WarningBrush, version, lineCount, documentHeight, height);
		AddDiagnosticBands(frame, severity: DiagnosticSeverity.Error, diagnostics, brush: ErrorBrush, version, lineCount, documentHeight, height);

		AddBands(frame, bands: MapMarks(lineNumbers: [_editor.TextArea.Caret.Line], lineCount, documentHeight, height), lane: 3, brush: CaretBrush);

		if (MinimapVisible)
			ShapeMinimap(frame, document, textView, height, scrollOffset, viewportHeight, documentHeight);

		return frame;
	}

	private void AddDiagnosticBands(
		RulerFrame frame,
		DiagnosticSeverity severity,
		IReadOnlyDictionary<DiagnosticSeverity, List<int>> diagnostics,
		Brush brush,
		int version,
		int lineCount,
		double documentHeight,
		double height
	)
	{
		if (!_diagnosticBands.TryGetValue(severity, out MarkBandCache? cache))
		{
			cache = new MarkBandCache();
			_diagnosticBands.Add(severity, cache);
		}

		AddBands(
			frame,

			bands: cache.Get(
				version,
				lineCount,
				documentHeight,
				height,
				map: () => MapMarks(lineNumbers: diagnostics[severity], lineCount, documentHeight, height)
			),

			lane: 2,
			brush
		);
	}

	private IReadOnlyList<OverviewBand> MapMarks(IReadOnlyList<int> lineNumbers, int lineCount, double documentHeight, double height) =>
		OverviewRulerOperations.MapMarks(lineNumbers, lineCount, GetVisualTop, documentHeight, rulerHeight: height, MinMarkHeight);

	private static void AddBands(RulerFrame frame, IReadOnlyList<OverviewBand> bands, int lane, Brush brush)
	{
		foreach (OverviewBand band in bands)
			frame.Marks.Add(new RulerMark(band, lane, brush));
	}

	// A change of a source, of the matches, of the diagnostics or of the text moves marks, so the bands mapped before it are mapped again. A
	// source may raise its event on any thread.
	private void DiscardBands() => Interlocked.Increment(ref _marksVersion);

	/// <summary>
	/// Copies rows of the minimap surface into the buffer the ruler keeps, and returns that buffer for a bitmap
	/// to read.
	/// </summary>
	/// <remarks>
	/// The buffer is at least as long as the rows and may be longer, so the caller reads the first
	/// <c>rowCount * Width</c> pixels.
	/// </remarks>
	private uint[] ReadRows(int firstRow, int rowCount)
	{
		int length = rowCount * _surface.Width;

		if (_rowBuffer.Length < length)
			_rowBuffer = new uint[length];

		_surface.CopyRows(firstRow, rowCount, _rowBuffer);

		return _rowBuffer;
	}

	private double GetVisualTop(int lineNumber) => TextView.GetVisualTopByDocumentLine(lineNumber);

	/// <summary>
	/// How a minimap maps the lines of the document to its rows: the lines one window line stands for, the stretch of its
	/// lines, the window lines, the pixel rows of one document line and the pixel rows that the lines take together.
	/// </summary>
	private readonly record struct MinimapRowPlan(int LineStep, int LineStretch, int WindowLineCount, double RowsPerLine, double ContentHeight);

	/// <summary>Returns the geometry of the minimap for a ruler height and a document, which the size mode of its options decides.</summary>
	private MinimapRowPlan GetMinimapRowPlan(double height, int lineCount)
	{
		// The surface never makes a line shorter than one device pixel, so the plan measures with that pitch too, and the lines that fit, the slider
		// and the press all agree with the rows that the surface paints at a device scale below one.
		double pitch = Math.Max(_minimapOptions.LinePitch, 1.0 / DeviceScale);

		// A whole number of lines fits the height, and a quotient that falls a hair under it still counts.
		int fitting = Math.Max(0, (int)((height / pitch) + FitTolerance));

		int step = 1;
		int stretch = 1;
		int windowLineCount = fitting;

		if (_minimapOptions.Size is not MinimapSizeMode.Proportional && fitting > 0 && lineCount > 0)
		{
			if (lineCount > fitting)
			{
				// Every n-th line, for the smallest n with which the whole document fits the height.
				step = (lineCount + fitting - 1) / fitting;
				windowLineCount = (lineCount + step - 1) / step;
			}
			else if (_minimapOptions.Size is MinimapSizeMode.Fill)
			{
				stretch = Math.Clamp(fitting / lineCount, 1, MaxLineStretch);
				windowLineCount = fitting / stretch;
			}
		}

		double rowsPerLine = pitch * stretch / step;

		return new MinimapRowPlan(step, stretch, windowLineCount, rowsPerLine, ContentHeight: Math.Min(lineCount, (long)windowLineCount * step) * rowsPerLine);
	}

	private void ShapeMinimap(
		RulerFrame frame,
		TextDocument document,
		TextView textView,
		double height,
		double scrollOffset,
		double viewportHeight,
		double documentHeight
	)
	{
		MinimapRowPlan plan = GetMinimapRowPlan(height, document.LineCount);

		double scrollRange = documentHeight - viewportHeight;
		double scrollFraction = scrollRange > 0.0 ? scrollOffset / scrollRange : 0.0;

		// The pixels follow the device scale of the element, which the surface repaints for when it changes.
		_surface.SetDeviceScale(DeviceScale);
		_surface.SetLayout(plan.LineStep, plan.LineStretch);
		_surface.Resize(plan.WindowLineCount);

		// A window that stands for several lines in each of its lines shows the whole document, so it never scrolls.
		_surface.ScrollTo(
			plan.LineStep > 1
				? 0
				: OverviewRulerOperations.GetMinimapFirstLineIndex(scrollFraction, document.LineCount, plan.WindowLineCount)
		);

		frame.MinimapWidth = _minimapWidth;

		DocumentLine? firstVisible = textView.GetDocumentLineByVisualTop(scrollOffset);
		DocumentLine? lastVisible = textView.GetDocumentLineByVisualTop(scrollOffset + viewportHeight);

		if (firstVisible is null)
			return;

		int firstIndex = firstVisible.LineNumber - 1;
		int lastIndex = (lastVisible?.LineNumber ?? document.LineCount) - 1;

		double top = Math.Clamp((firstIndex - _surface.FirstLineIndex) * plan.RowsPerLine, 0.0, height);
		double bottom = Math.Clamp((lastIndex - _surface.FirstLineIndex + 1) * plan.RowsPerLine, top, height);

		frame.MinimapSlider = new OverviewBand(top, Math.Max(bottom - top, MinMarkHeight));
		_minimapSlider = frame.MinimapSlider;
	}

	/// <summary>
	/// Paints the lines of the minimap window that changed since the last render and returns the rows that the bitmap
	/// must take.
	/// </summary>
	private (int FirstRow, int RowCount)? RenderMinimapRows()
	{
		TextDocument? document = TextView.Document;

		if (document is null)
			return null;

		_surface.Render(document.LineCount, lineIndex => GetLineText(document, lineIndex), _colorSource);

		return _surface.TakeDirtyRows();
	}

	private string GetLineText(TextDocument document, int lineIndex)
	{
		DocumentLine line = document.GetLineByNumber(lineIndex + 1);
		return document.GetText(line.Offset, Math.Min(line.Length, _minimapOptions.MaxColumns * 4));
	}

	private List<int> GetFindLineNumbers(TextDocument document)
	{
		if (_findLineNumbers is not null)
			return _findLineNumbers;

		List<int> lineNumbers = [];
		int previous = 0;

		foreach (Nickelony.CodeKit.Text.TextRange match in _findController?.Matches ?? [])
		{
			int lineNumber = document.GetLineByOffset(Math.Min(match.Offset, document.TextLength)).LineNumber;

			if (lineNumber != previous)
				lineNumbers.Add(lineNumber);

			previous = lineNumber;
		}

		_findLineNumbers = lineNumbers;

		return lineNumbers;
	}

	private IReadOnlyDictionary<DiagnosticSeverity, List<int>> GetDiagnosticLineNumbers(TextDocument document)
	{
		if (_diagnosticLineNumbers is not null)
			return _diagnosticLineNumbers;

		var lineNumbers = new Dictionary<DiagnosticSeverity, List<int>>
		{
			[DiagnosticSeverity.Error] = [],
			[DiagnosticSeverity.Warning] = [],
			[DiagnosticSeverity.Information] = [],
			[DiagnosticSeverity.Hint] = [],
		};

		foreach (DiagnosticSpan span in _diagnostics)
		{
			if (lineNumbers.TryGetValue(span.Severity, out List<int>? severityLineNumbers))
				severityLineNumbers.Add(document.GetLineByOffset(Math.Min(span.Range.Offset, document.TextLength)).LineNumber);
		}

		_diagnosticLineNumbers = lineNumbers;

		return lineNumbers;
	}

	private void HandleDocumentSwapped()
	{
		if (_document is not null)
			_document.Changed -= HandleDocumentChanged;

		_document = _editor.Document;
		_lastLineCount = _document?.LineCount ?? 0;
		_diagnosticLineNumbers = null;
		_findLineNumbers = null;

		DiscardBands();

		if (_document is not null)
			_document.Changed += HandleDocumentChanged;

		_surface.InvalidateAll();
		RequestRender();
	}

	private void HandleDocumentChanged(object? sender, DocumentChangeEventArgs e)
	{
		if (_document is not { } document)
			return;

		int lineCount = document.LineCount;
		int firstLineIndex = document.GetLineByOffset(Math.Min(e.Offset, document.TextLength)).LineNumber - 1;

		// Marks of earlier lines stay, so only the lines of the diagnostics and the matches below an edit that moved lines are stale, and the
		// next set of the host or the controller replaces them.
		_diagnosticLineNumbers = null;
		_findLineNumbers = null;

		DiscardBands();

		if (lineCount == _lastLineCount)
		{
			int lastLineIndex = document.GetLineByOffset(Math.Min(e.Offset + e.InsertionLength, document.TextLength)).LineNumber - 1;
			_surface.InvalidateLines(firstLineIndex, lastLineIndex);
		}
		else
		{
			// Lines moved, so every line from the edit down shows other text.
			_surface.InvalidateLines(firstLineIndex, int.MaxValue - 1);
		}

		_lastLineCount = lineCount;

		RequestRender();
	}

	private void HandleColorsChanged(object? sender, LineColorsChangedEventArgs e)
	{
		PostAction(() =>
		{
			_surface.InvalidateLines(e.FirstLineIndex, e.LastLineIndex);
			RequestRender();
		});
	}

	private void HandleFindControllerChanged(object? sender, EventArgs e)
	{
		_findLineNumbers = null;

		DiscardBands();
		RequestRender();
	}

	private void PostRender() => PostAction(RequestRender);

	/// <summary>Scrolls the editor to where a press or a drag at a point of the ruler points.</summary>
	/// <param name="x">The distance from the left edge of the ruler.</param>
	/// <param name="y">The distance from the top of the ruler.</param>
	/// <param name="height">The height of the ruler.</param>
	/// <param name="isStart"><see langword="true"/> for the press that starts a drag.</param>
	internal void ScrollToPoint(double x, double y, double height, bool isStart)
	{
		TextView textView = TextView;

		if (textView.Document is null || height <= 0.0)
			return;

		double offset;

		if (MinimapVisible && (isStart ? x < _minimapWidth : _dragGrabOffset is not null || _isRevealOnly))
		{
			offset = GetMinimapScrollOffset(textView.Document, y, height, isStart);
		}
		else
		{
			offset = OverviewRulerOperations.GetScrollOffset(
				rulerY: y,
				ViewportHeight,
				documentHeight: textView.DocumentHeight,
				rulerHeight: height
			);
		}

		ScrollOffsetRestorer.Restore(_editor, textView.ScrollOffset.X, offset);
	}

	/// <summary>Returns the scroll offset that a press or a move of a drag that started on the minimap asks for.</summary>
	/// <remarks>
	/// <para>
	/// A press on the slider keeps the scroll and keeps the grab offset, and a move maps the pointer to the scroll through
	/// the travel of the slider: the height of the lines that the minimap paints, less the slider, goes from the top to the
	/// bottom of the document, so a drag reaches both ends of a document that is longer than the window.
	/// </para>
	/// <para>
	/// A press elsewhere follows Visual Studio Code. A proportional minimap scrolls to the line under the pointer and
	/// starts no drag, because its window moves with the scroll and the slider would land away from the pointer. A minimap
	/// that fills or fits shows the whole document, so the press starts a drag as if it had hit the center of the slider.
	/// </para>
	/// <para>
	/// The slider stays under the pointer while every line has the height of one row; with wrapped or folded lines the
	/// slider counts lines and the scroll counts pixels, so it can drift from the pointer, and the drag still reaches both ends.
	/// </para>
	/// </remarks>
	private double GetMinimapScrollOffset(TextDocument document, double y, double height, bool isStart)
	{
		MinimapRowPlan plan = GetMinimapRowPlan(height, document.LineCount);
		double scrollRange = Math.Max(0.0, TextView.DocumentHeight - ViewportHeight);
		double travel = plan.ContentHeight - _minimapSlider.Height;

		if (!isStart)
		{
			return _dragGrabOffset is double grab && travel > 0.0
				? Math.Clamp((y - grab) / travel, 0.0, 1.0) * scrollRange
				: TextView.ScrollOffset.Y;
		}

		if (y >= _minimapSlider.Top && y <= _minimapSlider.Bottom)
		{
			_dragGrabOffset = y - _minimapSlider.Top;

			return TextView.ScrollOffset.Y;
		}

		if (_minimapOptions.Size is not MinimapSizeMode.Proportional && travel > 0.0)
		{
			_dragGrabOffset = _minimapSlider.Height / 2.0;

			return Math.Clamp((y - _dragGrabOffset.Value) / travel, 0.0, 1.0) * scrollRange;
		}

		int lineIndex = Math.Clamp(_surface.GetLineIndexAt(y), 0, document.LineCount - 1);

		// A press that only reveals a line starts no drag; a document that fits the minimap has nothing to drag.
		_isRevealOnly = _minimapOptions.Size is MinimapSizeMode.Proportional;
		_dragGrabOffset = _isRevealOnly ? null : 0.0;

		return Math.Clamp(GetVisualTop(lineIndex + 1) - (ViewportHeight / 2.0), 0.0, scrollRange);
	}

	/// <summary>Tells the ruler where the pointer is, so a minimap that shows its slider on mouse over follows it.</summary>
	/// <param name="x">The distance from the left edge of the ruler.</param>
	/// <param name="y">The distance from the top of the ruler.</param>
	/// <param name="height">The height of the ruler.</param>
	internal void UpdateMinimapHover(double x, double y, double height) =>
		SetPointerOverMinimap(MinimapVisible && x >= 0.0 && x < _minimapWidth && y >= 0.0 && y < height);

	/// <summary>Tells the ruler that the pointer left it.</summary>
	internal void ClearMinimapHover() => SetPointerOverMinimap(false);

	private void SetPointerOverMinimap(bool value)
	{
		if (value == _isPointerOverMinimap)
			return;

		_isPointerOverMinimap = value;

		if (_minimapOptions.SliderVisibility is MinimapSliderVisibilityMode.MouseOver)
			RequestRender();
	}

	internal void EndDrag()
	{
		_dragGrabOffset = null;
		_isRevealOnly = false;

		// A slider that shows on mouse over leaves with the end of the drag, unless the pointer is still over the minimap.
		if (_minimapOptions.SliderVisibility is MinimapSliderVisibilityMode.MouseOver)
			RequestRender();
	}

	/// <summary>Whether a minimap drag is under way, so the slider keeps its place under the pointer and shows.</summary>
	internal bool IsDragging => _dragGrabOffset is not null;

	/// <summary>The surface that the minimap paints into, which a test reads for its scale and its pixels.</summary>
	internal MinimapSurface Surface => _surface;
}
