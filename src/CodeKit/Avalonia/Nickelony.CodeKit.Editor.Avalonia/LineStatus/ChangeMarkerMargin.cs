using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.LineStatus;

namespace Nickelony.CodeKit.Editor.Avalonia.LineStatus;

/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='ChangeMarkerMargin.Class']/*"/>
public sealed partial class ChangeMarkerMargin : LineStatusMarginBase
{
	/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='MarkerBrushProperty']/*"/>
	public static readonly StyledProperty<IBrush?> MarkerBrushProperty = AvaloniaProperty.Register<ChangeMarkerMargin, IBrush?>(
		nameof(MarkerBrush),
		defaultValue: null,
		coerce: static (margin, value) => value ?? ((ChangeMarkerMargin)margin).GetThemedMarkerBrush()
	);

	static ChangeMarkerMargin()
	{
		// The base class already registers AffectsMeasure for MarginWidthProperty, so it is not repeated here.
		MarginWidthProperty.OverrideDefaultValue<ChangeMarkerMargin>(BarWidth);
		AffectsRender<ChangeMarkerMargin>(MarkerBrushProperty);
	}

	/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='MarkerBrush']/*"/>
	[AllowNull]
	public IBrush MarkerBrush
	{
		get => GetValue(MarkerBrushProperty) ?? GetThemedMarkerBrush();
		set => SetValue(MarkerBrushProperty, value);
	}

	/// <inheritdoc/>
	protected internal override void DrawMarker(DrawingContext drawingContext, VisualLine visualLine, double visualTop)
	{
		double markerWidth = GetEffectiveMarginWidth();

		drawingContext.DrawRectangle(
			brush: MarkerBrush,
			pen: null,
			rect: new Rect(x: 0.0, y: visualTop, width: markerWidth, height: visualLine.Height),
			radiusX: 0.0,
			radiusY: 0.0,
			boxShadows: default
		);
	}
}
