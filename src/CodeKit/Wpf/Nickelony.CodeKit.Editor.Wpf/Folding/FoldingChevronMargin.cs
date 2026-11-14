using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Folding;

/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Class']/*"/>
/// <remarks>
/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Remarks']/*"/>
/// </remarks>
public sealed partial class FoldingChevronMargin : AbstractMargin
{
	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPenProperty']/*"/>
	public static readonly DependencyProperty ChevronPenProperty = DependencyProperty.Register(
		name: nameof(ChevronPen),
		propertyType: typeof(Pen),
		ownerType: typeof(FoldingChevronMargin),

		typeMetadata: new FrameworkPropertyMetadata(
			defaultValue: null,
			flags: FrameworkPropertyMetadataOptions.AffectsRender,
			propertyChangedCallback: null,
			coerceValueCallback: (margin, value) => value ?? ((FoldingChevronMargin)margin).GetThemedChevronPen()
		)
	);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPen']/*"/>
	[AllowNull]
	public Pen ChevronPen
	{
		get => (Pen?)GetValue(ChevronPenProperty) ?? GetThemedChevronPen();
		set => SetValue(ChevronPenProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext) => Draw(drawingContext);

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
	{
		base.OnTextViewChanged(oldTextView, newTextView);
		Connect(oldTextView, newTextView);
	}

	/// <inheritdoc/>
	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		TrackPointer();
	}

	/// <inheritdoc/>
	protected override void OnMouseLeave(MouseEventArgs e)
	{
		base.OnMouseLeave(e);
		ForgetPointer();
	}

	/// <inheritdoc/>
	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonDown(e);

		if (!e.Handled && ToggleFoldAt(e.GetPosition(this).Y))
			e.Handled = true;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A chevron shows only while the pointer rests on the margin, so a press anywhere on a fold's first row has to reach the margin.
	/// </remarks>
	protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
		new PointHitTestResult(this, hitTestParameters.HitPoint);

	private partial double GetRenderedWidth() => RenderSize.Width;
}
