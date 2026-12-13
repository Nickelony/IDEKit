using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Automation.Peers;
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

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ExpandedChevronsProperty']/*"/>
	public static readonly DependencyProperty ExpandedChevronsProperty = DependencyProperty.Register(
		name: nameof(ExpandedChevrons),
		propertyType: typeof(FoldingChevronMode),
		ownerType: typeof(FoldingChevronMargin),
		typeMetadata: new FrameworkPropertyMetadata(FoldingChevronMode.OnGutterHover, FrameworkPropertyMetadataOptions.AffectsRender)
	);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FadeDurationProperty']/*"/>
	public static readonly DependencyProperty FadeDurationProperty = DependencyProperty.Register(
		name: nameof(FadeDuration),
		propertyType: typeof(TimeSpan),
		ownerType: typeof(FoldingChevronMargin),
		typeMetadata: new PropertyMetadata(DefaultFadeDuration),
		validateValueCallback: value => (TimeSpan)value >= TimeSpan.Zero
	);

	private readonly PointerPrimitives _pointer = PointerPrimitives.Default;

	private TextArea? _gutterArea;

	/// <summary>Creates a margin that reads the position of the pointer through <paramref name="pointer"/>.</summary>
	internal FoldingChevronMargin(PointerPrimitives pointer)
		: this() => _pointer = pointer;

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPen']/*"/>
	[AllowNull]
	public Pen ChevronPen
	{
		get => (Pen?)GetValue(ChevronPenProperty) ?? GetThemedChevronPen();
		set => SetValue(ChevronPenProperty, value);
	}

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ExpandedChevrons']/*"/>
	public FoldingChevronMode ExpandedChevrons
	{
		get => (FoldingChevronMode)GetValue(ExpandedChevronsProperty);
		set => SetValue(ExpandedChevronsProperty, value);
	}

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FadeDuration']/*"/>
	public TimeSpan FadeDuration
	{
		get => (TimeSpan)GetValue(FadeDurationProperty);
		set => SetValue(FadeDurationProperty, value);
	}

	/// <inheritdoc/>
	// A margin is a plain element, which has no peer unless it makes one, so its name would never reach automation.
	protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext) => Draw(drawingContext);

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
	{
		base.OnTextViewChanged(oldTextView, newTextView);
		Connect(oldTextView, newTextView);
	}

	/// <inheritdoc/>
	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		base.OnMouseLeftButtonDown(e);

		if (!e.Handled && ToggleFoldAt(_pointer.GetPosition(e, this).Y))
			e.Handled = true;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A chevron may be hidden when it is pressed, so a press anywhere on a fold's first row has to reach the margin.
	/// </remarks>
	protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
		new PointHitTestResult(this, hitTestParameters.HitPoint);

	private partial double GetRenderedWidth() => RenderSize.Width;

	private partial void ListenToGutter(TextView? textView)
	{
		if (_gutterArea is not null)
		{
			_gutterArea.RemoveHandler(MouseMoveEvent, (MouseEventHandler)HandleGutterMouseMove);
			_gutterArea.MouseLeave -= HandleGutterMouseLeave;
		}

		_gutterArea = FindTextArea(textView);

		if (_gutterArea is null)
			return;

		// The text area sees every move over the gutter, whichever margin sits under the pointer and whether or not that margin handled it.
		_gutterArea.AddHandler(MouseMoveEvent, (MouseEventHandler)HandleGutterMouseMove, handledEventsToo: true);
		_gutterArea.MouseLeave += HandleGutterMouseLeave;
	}

	private void HandleGutterMouseMove(object sender, MouseEventArgs e)
	{
		if (_gutterArea is not { } textArea || TextView is not { } textView)
			return;

		HandleGutterPointer(_pointer.GetPosition(e, textArea).X, textView.TranslatePoint(new Point(0.0, 0.0), textArea).X);
	}

	private void HandleGutterMouseLeave(object sender, MouseEventArgs e) => ForgetPointer();

	private static partial void DrawFaded(DrawingContext drawingContext, Pen pen, StreamGeometry geometry, double opacity)
	{
		drawingContext.PushOpacity(opacity);
		drawingContext.DrawGeometry(null, pen, geometry);
		drawingContext.Pop();
	}
}
