using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using ResourceKey = string;

namespace Nickelony.CodeKit.Editor.Avalonia.LineStatus;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.Editor.Wpf.LineStatus;

#endif // AVALONIA

public abstract partial class LineStatusIconMarginBase
{
	private static readonly Brush s_fallbackIconBrush = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	// The brush of the key of the margin, which the icon takes while no brush is assigned to IconBrush.
	private readonly ThemeResourceSource<Brush> _themedIconBrush;

	// The marker layout computed for the current marker properties, together with the stamp it was computed
	// for. The stamp is bumped whenever a property the layout depends on changes, so a render pass that
	// draws several markers reuses one computation instead of rereading the icon geometry, the margin width,
	// and the font size per marked line. These fields are touched on the margin's dispatcher thread only.
	private MarkerLayout _markerLayout;

	private Geometry? _cachedLayoutGeometry;

	private int _layoutStamp;
	private int _computedLayoutStamp = -1;

	// The pointer position in the margin's space, or null when the pointer is outside the margin. The preview resolves its line at draw time,
	// so a scroll that moves the text under a resting pointer moves the preview with it.
	private Point? _pointerPosition;

	private double _hoverPreviewOpacity;

	/// <summary>
	/// Creates a margin whose icon takes the brush of the key
	/// <see cref="EditorResourceKeys.LineStatusIconMarginIconBrush"/> until a brush is assigned.
	/// </summary>
	protected LineStatusIconMarginBase()
		: this(EditorResourceKeys.LineStatusIconMarginIconBrush, s_fallbackIconBrush) { }

	/// <summary>Creates a margin whose icon takes the brush of a key of its own until a brush is assigned.</summary>
	/// <param name="iconBrushKey">
	/// The key of the brush, which the margin resolves through itself, so a switch of the theme variant repaints
	/// the icon.
	/// </param>
	/// <param name="fallbackIconBrush">The brush while no resource answers the key.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="iconBrushKey"/> or <paramref name="fallbackIconBrush"/> is <see langword="null"/>.
	/// </exception>
	protected LineStatusIconMarginBase(ResourceKey iconBrushKey, Brush fallbackIconBrush)
	{
		ArgumentNullException.ThrowIfNull(iconBrushKey);
		ArgumentNullException.ThrowIfNull(fallbackIconBrush);

		_themedIconBrush = new ThemeResourceSource<Brush>(this, iconBrushKey, fallbackIconBrush);
		_themedIconBrush.Changed += (_, _) => CoerceValue(IconBrushProperty);

		// WPF coerces a default value only on request, so this call makes an unset property read as the brush of the key.
		CoerceValue(IconBrushProperty);
	}

	/// <summary>Resolves the brush of the key, which an unset <c>IconBrush</c> coerces to.</summary>
	private Brush GetThemedIconBrush() => _themedIconBrush.Value;

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='HoverPreviewOpacity']/*"/>
	public double HoverPreviewOpacity
	{
		get => _hoverPreviewOpacity;
		set
		{
			if (!double.IsFinite(value) || value < 0.0 || value > 1.0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The opacity must be a finite value from 0 through 1.");

			if (value == _hoverPreviewOpacity)
				return;

			_hoverPreviewOpacity = value;
			InvalidateVisual();
		}
	}

	/// <summary>Determines whether the icon geometry's bounds describe a paintable icon.</summary>
	/// <param name="bounds">The bounds of the icon geometry.</param>
	/// <returns>
	/// <see langword="true"/> when the icon paints; otherwise, <see langword="false"/> and the margin draws nothing.
	/// </returns>
	private static partial bool HasUsableBounds(Rect bounds);

	/// <summary>
	/// Determines whether a marker layout computed for the geometry stays valid until a property of the margin changes.
	/// </summary>
	/// <param name="iconGeometry">The icon geometry the layout derives from.</param>
	/// <returns>
	/// <see langword="true"/> when the layout can be cached; otherwise, <see langword="false"/> and every draw
	/// recomputes it.
	/// </returns>
	private static partial bool IsLayoutCacheable(Geometry iconGeometry);

	/// <summary>Creates the matrix that carries the scale and the placement every marker shares.</summary>
	/// <param name="placement">The placement computed for the icon's bounds.</param>
	/// <returns>The engine's matrix for the placement, with no vertical offset of a marker applied.</returns>
	private static partial Matrix CreateBaseMatrix(LineStatusIconPlacement placement);

	/// <summary>Draws the icon geometry with the shared layout moved down by the icon's top.</summary>
	/// <param name="drawingContext">The context the margin draws into.</param>
	/// <param name="iconGeometry">The icon geometry to draw.</param>
	/// <param name="layout">The marker layout of the icon.</param>
	/// <param name="iconTop">The top of the icon in the margin's coordinate space.</param>
	private partial void DrawIcon(DrawingContext drawingContext, Geometry iconGeometry, MarkerLayout layout, double iconTop);

	/// <summary>
	/// Draws the icon geometry at the preview opacity, which the engine's drawing context opens and closes
	/// in its own way.
	/// </summary>
	/// <param name="drawingContext">The context the margin draws into.</param>
	/// <param name="iconGeometry">The icon geometry to draw.</param>
	/// <param name="layout">The marker layout of the icon.</param>
	/// <param name="iconTop">The top of the icon in the margin's coordinate space.</param>
	private partial void DrawPreviewIcon(DrawingContext drawingContext, Geometry iconGeometry, MarkerLayout layout, double iconTop);

	/// <inheritdoc/>
	protected internal override void DrawMarker(DrawingContext drawingContext, VisualLine visualLine, double visualTop)
	{
		Geometry iconGeometry = IconGeometry;
		MarkerLayout layout = GetMarkerLayout(iconGeometry);

		if (!layout.HasIcon)
			return;

		DrawIcon(drawingContext, iconGeometry, layout, iconTop: visualTop + GetIconTopWithinLine(visualLine, layout.IconHeight));
	}

	/// <summary>
	/// Draws the icon at a reduced opacity on the line under the pointer, so a margin without a marker there reads
	/// as clickable.
	/// </summary>
	/// <param name="drawingContext">The context the margin draws into.</param>
	/// <remarks>
	/// A margin whose <see cref="HoverPreviewOpacity"/> is zero draws no preview. A line that carries a marker
	/// keeps its marker, and a pointer outside the visible lines draws nothing.
	/// </remarks>
	internal void DrawHoverPreview(DrawingContext drawingContext)
	{
		if (_hoverPreviewOpacity <= 0.0 || _pointerPosition is not { } pointer || TextView is not { } textView || !textView.VisualLinesValid)
			return;

		if (!TryGetVisualLineAt(pointer, out VisualLine? visualLine))
			return;

		// A marked line already draws its marker, so a preview on it would paint the icon twice.
		if (MarkedLineWalker.ContainsLine(GetMarkedLineNumbers(), visualLine.FirstDocumentLine.LineNumber))
			return;

		Geometry iconGeometry = IconGeometry;
		MarkerLayout layout = GetMarkerLayout(iconGeometry);

		if (!layout.HasIcon)
			return;

		double visualTop = visualLine.VisualTop - textView.VerticalOffset;

		DrawPreviewIcon(drawingContext, iconGeometry, layout, iconTop: visualTop + GetIconTopWithinLine(visualLine, layout.IconHeight));
	}

	/// <summary>Records where the pointer rests in the margin, which the margin previews its icon at.</summary>
	/// <param name="position">
	/// The pointer position in the margin's space, or <see langword="null"/> when the pointer left the margin.
	/// </param>
	private void SetPointer(Point? position)
	{
		if (position == _pointerPosition)
			return;

		_pointerPosition = position;
		InvalidateVisual();
	}

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='TryHandleClickAt']/*"/>
	public bool TryHandleClickAt(Point position) => TryGetVisualLineAt(position, out VisualLine? visualLine) && OnIconClicked(visualLine, position);

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='OnIconClicked']/*"/>
	protected virtual bool OnIconClicked(VisualLine visualLine, Point position) => false;

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='TryGetVisualLineAt']/*"/>
	protected bool TryGetVisualLineAt(Point position, [NotNullWhen(true)] out VisualLine? visualLine)
	{
		TextView? textView = TextView;

		if (textView is null || !textView.VisualLinesValid)
		{
			visualLine = null;
			return false;
		}

		visualLine = textView.GetVisualLineFromVisualTop(position.Y + textView.VerticalOffset);
		return visualLine is not null;
	}

	/// <summary>Discards the cached marker layout so the next marker draw recomputes it.</summary>
	private void InvalidateMarkerLayout() => _layoutStamp++;

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='GetMarkerLayout']/*"/>
	private MarkerLayout GetMarkerLayout(Geometry iconGeometry)
	{
		// A geometry whose bounds can change without a property change is not cached, because the stamp
		// cannot observe that change.
		if (!IsLayoutCacheable(iconGeometry))
			return CreateMarkerLayout(iconGeometry);

		// The cache is keyed on the property stamp and the geometry reference: a different geometry instance,
		// the margin width, the font size, or the arranged width all invalidate it.
		if (_computedLayoutStamp != _layoutStamp || !ReferenceEquals(_cachedLayoutGeometry, iconGeometry))
		{
			_markerLayout = CreateMarkerLayout(iconGeometry);
			_computedLayoutStamp = _layoutStamp;
			_cachedLayoutGeometry = iconGeometry;
		}

		return _markerLayout;
	}

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='CreateMarkerLayout']/*"/>
	private MarkerLayout CreateMarkerLayout(Geometry iconGeometry)
	{
		Rect bounds = iconGeometry.Bounds;

		// An icon without usable bounds (the base default) draws nothing.
		if (!HasUsableBounds(bounds))
			return default;

		LineStatusIconPlacement placement = LineStatusIconOperations.Place(
			boundsLeft: bounds.Left,
			boundsTop: bounds.Top,
			boundsWidth: bounds.Width,
			boundsHeight: bounds.Height,
			fontScale: GetFontScale(),
			marginWidth: GetEffectiveMarginWidth()
		);

		return new MarkerLayout(HasIcon: true, placement.IconHeight, BaseMatrix: CreateBaseMatrix(placement));
	}

	/// <summary>
	/// Returns the icon's top offset within its visual line, clamped into the box of the line's first text row.
	/// </summary>
	private static double GetIconTopWithinLine(VisualLine visualLine, double iconHeight)
	{
		double firstRowHeight = visualLine.TextLines.Count > 0 ? visualLine.TextLines[0].Height : visualLine.Height;
		return LineStatusIconOperations.GetTopWithinLine(visualLine.Height, firstRowHeight, iconHeight);
	}

	/// <include file="../../docs/LineStatusIconMarginBase.xml" path="doc/members/member[@name='MarkerLayout']/*"/>
	private readonly record struct MarkerLayout(bool HasIcon, double IconHeight, Matrix BaseMatrix);
}
