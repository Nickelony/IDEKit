using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Folding;

/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Class']/*"/>
/// <remarks>
/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Remarks']/*"/>
/// </remarks>
public sealed partial class FoldingChevronMargin : AbstractMargin
{
	private static readonly Brush s_sampleChevronBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xB4, r: 0x80, g: 0x80, b: 0x80));

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='SampleChevronPen']/*"/>
	public static Pen SampleChevronPen { get; } = BrushAndPenFactory.CreatePen(s_sampleChevronBrush, 1.4);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPenProperty']/*"/>
	public static readonly DependencyProperty ChevronPenProperty = DependencyProperty.Register(
		name: nameof(ChevronPen),
		propertyType: typeof(Pen),
		ownerType: typeof(FoldingChevronMargin),
		typeMetadata: new FrameworkPropertyMetadata(SampleChevronPen, FrameworkPropertyMetadataOptions.AffectsRender),
		validateValueCallback: ValidateChevronPen
	);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPen']/*"/>
	/// <exception cref="ArgumentException">
	/// The value assigned through <c>SetValue</c> or XAML is <see langword="null"/>; the property's validation
	/// callback rejects it. A direct assignment of <see langword="null"/> throws <see cref="ArgumentNullException"/> from the setter
	/// before the callback runs.
	/// </exception>
	public Pen ChevronPen
	{
		get => (Pen)GetValue(ChevronPenProperty);
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			SetValue(ChevronPenProperty, value);
		}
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

	private partial Pen GetChevronPen() => ChevronPen;

	private partial double GetRenderedWidth() => RenderSize.Width;

	/// <summary>Rejects <see langword="null"/> so XAML and <c>SetValue</c> assignments cannot crash the render pass.</summary>
	private static bool ValidateChevronPen(object value) => value is not null;
}
