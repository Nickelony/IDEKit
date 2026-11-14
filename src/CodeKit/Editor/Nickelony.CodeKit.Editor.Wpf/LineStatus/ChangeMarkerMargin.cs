using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.LineStatus;

/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='ChangeMarkerMargin.Class']/*"/>
public sealed partial class ChangeMarkerMargin : LineStatusMarginBase
{
	static ChangeMarkerMargin()
	{
		// The AffectsMeasure flag is not repeated because WPF merges the base metadata's flags into an override,
		// so the base registration already applies.
		MarginWidthProperty.OverrideMetadata(typeof(ChangeMarkerMargin), new FrameworkPropertyMetadata(BarWidth));
	}

	/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='MarkerBrushProperty']/*"/>
	public static readonly DependencyProperty MarkerBrushProperty = DependencyProperty.Register(
		name: nameof(MarkerBrush),
		propertyType: typeof(Brush),
		ownerType: typeof(ChangeMarkerMargin),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: null,
			flags: FrameworkPropertyMetadataOptions.AffectsRender,
			propertyChangedCallback: null,
			coerceValueCallback: (margin, value) => value ?? ((ChangeMarkerMargin)margin).GetThemedMarkerBrush()
		)
	);

	/// <include file="../../../../../shared/docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='MarkerBrush']/*"/>
	[AllowNull]
	public Brush MarkerBrush
	{
		get => (Brush?)GetValue(MarkerBrushProperty) ?? GetThemedMarkerBrush();
		set => SetValue(MarkerBrushProperty, value);
	}

	/// <inheritdoc/>
	protected internal override void DrawMarker(DrawingContext drawingContext, VisualLine visualLine, double visualTop)
	{
		double markerWidth = GetEffectiveMarginWidth();
		drawingContext.DrawRectangle(MarkerBrush, null, new Rect(x: 0.0, y: visualTop, width: markerWidth, height: visualLine.Height));
	}
}
