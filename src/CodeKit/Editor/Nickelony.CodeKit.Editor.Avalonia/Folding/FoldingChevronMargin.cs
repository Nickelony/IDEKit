using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPenProperty']/*"/>
	public static readonly StyledProperty<IPen?> ChevronPenProperty = AvaloniaProperty.Register<FoldingChevronMargin, IPen?>(
		nameof(ChevronPen),
		defaultValue: null,
		coerce: static (margin, value) => value ?? ((FoldingChevronMargin)margin).GetThemedChevronPen()
	);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ExpandedChevronsProperty']/*"/>
	public static readonly StyledProperty<FoldingChevronMode> ExpandedChevronsProperty = AvaloniaProperty.Register<
		FoldingChevronMargin,
		FoldingChevronMode
	>(nameof(ExpandedChevrons), defaultValue: FoldingChevronMode.OnGutterHover);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FadeDurationProperty']/*"/>
	public static readonly StyledProperty<TimeSpan> FadeDurationProperty = AvaloniaProperty.Register<FoldingChevronMargin, TimeSpan>(
		nameof(FadeDuration),
		defaultValue: DefaultFadeDuration,
		validate: static value => value >= TimeSpan.Zero
	);

	private TextArea? _gutterArea;

	static FoldingChevronMargin() => AffectsRender<FoldingChevronMargin>(ChevronPenProperty, ExpandedChevronsProperty);

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ChevronPen']/*"/>
	[AllowNull]
	public IPen ChevronPen
	{
		get => GetValue(ChevronPenProperty) ?? GetThemedChevronPen();
		set => SetValue(ChevronPenProperty, value);
	}

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='ExpandedChevrons']/*"/>
	public FoldingChevronMode ExpandedChevrons
	{
		get => GetValue(ExpandedChevronsProperty);
		set => SetValue(ExpandedChevronsProperty, value);
	}

	/// <include file="../../../../../shared/docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FadeDuration']/*"/>
	public TimeSpan FadeDuration
	{
		get => GetValue(FadeDurationProperty);
		set => SetValue(FadeDurationProperty, value);
	}

	/// <inheritdoc/>
	public override void Render(DrawingContext context)
	{
		MarginHitAreaOperations.Fill(context, Bounds.Size);
		Draw(context);
	}

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
	{
		base.OnTextViewChanged(oldTextView, newTextView);
		Connect(oldTextView, newTextView);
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

	private partial double GetRenderedWidth() => Bounds.Width;

	private partial void ListenToGutter(TextView? textView)
	{
		if (_gutterArea is not null)
		{
			_gutterArea.RemoveHandler(PointerMovedEvent, HandleGutterPointerMoved);
			_gutterArea.PointerExited -= HandleGutterPointerExited;
		}

		_gutterArea = FindTextArea(textView);

		if (_gutterArea is null)
			return;

		// The text area sees every move over the gutter, whichever margin sits under the pointer and whether or not that margin handled it.
		_gutterArea.AddHandler(
			routedEvent: PointerMovedEvent,
			handler: HandleGutterPointerMoved,
			routes: RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		_gutterArea.PointerExited += HandleGutterPointerExited;
	}

	private void HandleGutterPointerMoved(object? sender, PointerEventArgs e)
	{
		if (_gutterArea is not { } textArea || TextView is not { } textView)
			return;

		HandleGutterPointer(e.GetPosition(textArea).X, textView.TranslatePoint(new Point(0.0, 0.0), textArea)?.X ?? 0.0);
	}

	private void HandleGutterPointerExited(object? sender, PointerEventArgs e) => ForgetPointer();

	private static partial void DrawFaded(DrawingContext drawingContext, IPen pen, StreamGeometry geometry, double opacity)
	{
		using (drawingContext.PushOpacity(opacity))
			drawingContext.DrawGeometry(brush: null, pen, geometry);
	}
}
