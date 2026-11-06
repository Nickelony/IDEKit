using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;

namespace Nickelony.CodeKit.Editor.Avalonia.Folding;

/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Class']/*"/>
/// <remarks>
/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingChevronMargin.Remarks']/*"/>
/// </remarks>
public sealed partial class FoldingChevronMargin : AbstractMargin
{
	private static readonly IBrush s_sampleChevronBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xB4, r: 0x80, g: 0x80, b: 0x80));

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='SampleChevronPen']/*"/>
	public static IPen SampleChevronPen { get; } = BrushAndPenFactory.CreatePen(s_sampleChevronBrush, 1.4);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPenProperty']/*"/>
	public static readonly StyledProperty<IPen> ChevronPenProperty = AvaloniaProperty.Register<FoldingChevronMargin, IPen>(
		nameof(ChevronPen),
		defaultValue: SampleChevronPen,
		validate: static value => value is not null
	);

	static FoldingChevronMargin() => AffectsRender<FoldingChevronMargin>(ChevronPenProperty);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPen']/*"/>
	public IPen ChevronPen
	{
		get => GetValue(ChevronPenProperty);
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			SetValue(ChevronPenProperty, value);
		}
	}

	/// <inheritdoc/>
	public override void Render(DrawingContext context)
	{
		// Avalonia hit-tests a control against the geometry it paints, so a margin that paints only its chevrons is not
		// hit-testable on a row without one. A transparent fill over the whole bounds makes the entire strip reachable.
		if (Bounds.Width > 0.0 && Bounds.Height > 0.0)
			context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

		Draw(context);
	}

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
	{
		base.OnTextViewChanged(oldTextView, newTextView);
		Connect(oldTextView, newTextView);
	}

	/// <inheritdoc/>
	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		TrackPointer();
	}

	/// <inheritdoc/>
	protected override void OnPointerExited(PointerEventArgs e)
	{
		base.OnPointerExited(e);
		ForgetPointer();
	}

	/// <inheritdoc/>
	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);

		// The pointer update kind is tested instead of IsLeftButtonPressed so a pen or touch press (which has no
		// mouse buttons) still toggles the fold; a right-button press keeps its context gesture.
		if (e.Handled || e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
			return;

		if (ToggleFoldAt(e.GetPosition(this).Y))
			e.Handled = true;
	}

	private partial IPen GetChevronPen() => ChevronPen;

	private partial double GetRenderedWidth() => Bounds.Width;
}
