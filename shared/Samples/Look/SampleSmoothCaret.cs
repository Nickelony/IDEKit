using System.Diagnostics;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using EngineBrush = Avalonia.Media.IBrush;
using EngineElement = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using EngineBrush = System.Windows.Media.Brush;
using EngineElement = System.Windows.FrameworkElement;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Draws the caret of one editor in a text-view layer of its own, two pixels wide, and hides the caret that the engine draws.
/// </summary>
/// <remarks>
/// The drawn caret glides to each new position and fades in and out instead of switching.
/// The engine's caret is a one-pixel rectangle (WPF: the system caret width; Avalonia:
/// half a unit) that blinks on and off, and neither the width nor the blink is a property. The layer asks the caret
/// for its rectangle and follows its position, so editing, selection and the input method are unaffected.
/// </remarks>
internal sealed class SampleSmoothCaret : IDisposable
{
	private const double CaretWidth = 2.0;

	/// <summary>
	/// The time in seconds in which the drawn caret covers about two thirds of the way to the caret.
	/// </summary>
	/// <remarks>The time is 0.025 seconds, so the caret settles in about 80 milliseconds, as the smooth caret animation of Visual Studio Code does.</remarks>
	private const double GlideSeconds = 0.025;

	/// <summary>The length of one blink: visible, fading out, hidden, fading in.</summary>
	private const double BlinkSeconds = 1.0;

	private readonly TextArea _textArea;
	private readonly CaretLayer _layer;
	private readonly SampleFrameTimer _timer;
	private readonly Stopwatch _clock = Stopwatch.StartNew();
	private readonly EngineBrush? _engineCaretBrush;

	private TimeSpan _lastFrame;
	private TimeSpan _blinkStart;

	private Rect? _target;

	/// <param name="editor">The editor whose caret is drawn.</param>
	internal SampleSmoothCaret(TextEditor editor)
	{
		_textArea = editor.TextArea;
		_layer = new CaretLayer(_textArea.TextView);
		_timer = new SampleFrameTimer(HandleFrame);

		_engineCaretBrush = _textArea.Caret.CaretBrush;
		_textArea.Caret.CaretBrush = Brushes.Transparent;

		_textArea.TextView.InsertLayer(_layer, KnownLayer.Caret, LayerInsertionPosition.Above);

		_textArea.Caret.PositionChanged += HandleCaretMoved;
		_textArea.TextView.VisualLinesChanged += HandleCaretMoved;

#if AVALONIA
		_textArea.GotFocus += HandleFocusChanged;
		_textArea.LostFocus += HandleFocusChanged;
#else
		_textArea.GotKeyboardFocus += HandleFocusChanged;
		_textArea.LostKeyboardFocus += HandleFocusChanged;
#endif

		Retarget(snap: true);
		HandleFocusChanged(sender: null, e: null);
	}

	/// <summary>Gives the caret the text color of a theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_layer.CaretBrush = theme.Foreground.ToBrush();
		_layer.InvalidateVisual();
	}

	public void Dispose()
	{
		_timer.Stop();

		_textArea.Caret.PositionChanged -= HandleCaretMoved;
		_textArea.TextView.VisualLinesChanged -= HandleCaretMoved;

#if AVALONIA
		_textArea.GotFocus -= HandleFocusChanged;
		_textArea.LostFocus -= HandleFocusChanged;
#else
		_textArea.GotKeyboardFocus -= HandleFocusChanged;
		_textArea.LostKeyboardFocus -= HandleFocusChanged;
#endif

		_textArea.TextView.Layers.Remove(_layer);
		_textArea.Caret.CaretBrush = _engineCaretBrush;
	}

	private bool IsFocused =>
#if AVALONIA
		_textArea.IsFocused;
#else
		_textArea.IsKeyboardFocused;
#endif

	private void HandleCaretMoved(object? sender, EventArgs e)
	{
		Retarget(snap: false);
		_blinkStart = _clock.Elapsed;
	}

#if AVALONIA
	private void HandleFocusChanged(object? sender, RoutedEventArgs? e) => UpdateRunning();
#else
	private void HandleFocusChanged(object? sender, KeyboardFocusChangedEventArgs? e) => UpdateRunning();
#endif

	private void UpdateRunning()
	{
		_blinkStart = _clock.Elapsed;
		_lastFrame = _clock.Elapsed;

		if (IsFocused)
			_timer.Start();
		else
			_timer.Stop();

		_layer.IsCaretVisible = IsFocused;
		_layer.Opacity = 1.0;

		_layer.InvalidateVisual();
	}

	private void Retarget(bool snap)
	{
		// The caret reports an empty rectangle while it has no document and no line to stand on.
		Rect rectangle = _textArea.Document is null ? default : _textArea.Caret.CalculateCaretRectangle();
		_target = rectangle.Width > 0.0 && rectangle.Height > 0.0 ? rectangle : null;

		if (snap || _layer.Shown is null)
			_layer.Shown = _target;

		_timer.Start();
	}

	private void HandleFrame()
	{
		TimeSpan now = _clock.Elapsed;
		double seconds = (now - _lastFrame).TotalSeconds;

		_lastFrame = now;

		if (_target is { } target && _layer.Shown is { } shown)
		{
			// A user who turned animation effects off sees the caret jump to its new place.
			double follow = MotionPreference.AreAnimationsEnabled ? 1.0 - Math.Exp(-seconds / GlideSeconds) : 1.0;

			double x = Settle(shown.X, target.X, follow);
			double y = Settle(shown.Y, target.Y, follow);

			_layer.Shown = new Rect(x, y, width: target.Width, height: target.Height);
		}

		_layer.Opacity = BlinkOpacity((now - _blinkStart).TotalSeconds % BlinkSeconds);
		_layer.InvalidateVisual();

		if (!IsFocused)
			_timer.Stop();
	}

	private static double Settle(double current, double target, double follow) =>
		Math.Abs(target - current) < 0.25 ? target : current + ((target - current) * follow);

	// The keyframes of the smooth blink of Monaco: solid for a tenth of the cycle, a fade out, hidden, a fade in.
	private static double BlinkOpacity(double position)
	{
		double fraction = position / BlinkSeconds;

		return fraction switch
		{
			< 0.1 => 1.0,
			< 0.3 => 1.0 - Ease((fraction - 0.1) / 0.2),
			< 0.7 => 0.0,
			< 0.9 => Ease((fraction - 0.7) / 0.2),
			_ => 1.0,
		};
	}

	private static double Ease(double progress) => progress * progress * (3.0 - (2.0 * progress));

	/// <summary>The layer that draws the caret over the text.</summary>
	private sealed class CaretLayer : EngineElement
	{
		private readonly TextView _textView;

		internal CaretLayer(TextView textView)
		{
			_textView = textView;
			IsHitTestVisible = false;
		}

		/// <summary>The rectangle that is drawn, in document coordinates.</summary>
		internal Rect? Shown { get; set; }

		internal EngineBrush? CaretBrush { get; set; }

		internal bool IsCaretVisible { get; set; }

#if AVALONIA
		/// <inheritdoc/>
		public override void Render(DrawingContext drawingContext) => Draw(drawingContext);
#else
		/// <inheritdoc/>
		protected override void OnRender(DrawingContext drawingContext) => Draw(drawingContext);
#endif

		private void Draw(DrawingContext drawingContext)
		{
			if (!IsCaretVisible || Shown is not { } shown || CaretBrush is null)
				return;

			var rectangle = new Rect(
				x: shown.X - _textView.HorizontalOffset,
				y: shown.Y - _textView.VerticalOffset,
				width: CaretWidth,
				height: shown.Height
			);

			drawingContext.DrawRectangle(CaretBrush, pen: null, rectangle);
		}
	}
}
