using System.Diagnostics;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Nickelony.Toolkit.Theming.Avalonia;
#else
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using Nickelony.Toolkit.Theming.Wpf;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>Scrolls one editor by the mouse wheel in an eased glide to the new position instead of in a jump.</summary>
/// <remarks>
/// The engines scroll by a whole step on each wheel notch. The glide takes the wheel event before the engine,
/// adds the step to the position it is gliding to, so that quick notches add up, and moves the scroll position
/// of the editor a little on each frame.
/// </remarks>
internal sealed class SampleSmoothScroll : IDisposable
{
	/// <summary>The lines one wheel notch scrolls, which the engine scrolls by too.</summary>
	private const int LinesPerNotch = 3;

	/// <summary>
	/// The time in seconds in which the view covers about two thirds of the way to the position it glides to.
	/// </summary>
	/// <remarks>The time is 0.04 seconds, so one notch settles in about 130 milliseconds, as the smooth scrolling of Visual Studio Code takes.</remarks>
	private const double GlideSeconds = 0.04;

	private readonly TextEditor _editor;
	private readonly SampleFrameTimer _timer;
	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private TimeSpan _lastFrame;

	private double _current;
	private double _target;

#if AVALONIA
	private ScrollViewer? _scrollViewer;
#endif

	/// <param name="editor">The editor whose wheel scrolling glides.</param>
	internal SampleSmoothScroll(TextEditor editor)
	{
		_editor = editor;
		_timer = new SampleFrameTimer(HandleFrame);

#if AVALONIA
		_editor.AddHandler(InputElement.PointerWheelChangedEvent, HandleWheel, RoutingStrategies.Tunnel);
#else
		_editor.PreviewMouseWheel += HandleWheel;
#endif
	}

	public void Dispose()
	{
		_timer.Stop();

#if AVALONIA
		_editor.RemoveHandler(InputElement.PointerWheelChangedEvent, HandleWheel);
#else
		_editor.PreviewMouseWheel -= HandleWheel;
#endif
	}

#if AVALONIA
	private void HandleWheel(object? sender, PointerWheelEventArgs e)
	{
		// A modifier belongs to a zoom or a horizontal scroll, which the engine keeps, and a user who turned animation effects off keeps its jump.
		if (e.KeyModifiers != KeyModifiers.None || e.Delta.Y == 0.0 || !MotionPreference.AreAnimationsEnabled)
			return;

		Glide(-e.Delta.Y * LinesPerNotch * _editor.TextArea.TextView.DefaultLineHeight);
		e.Handled = true;
	}

	private double CurrentOffset => _editor.VerticalOffset;

	private void ScrollTo(double offset)
	{
		_scrollViewer ??= _editor.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

		if (_scrollViewer is not null)
			_scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, offset);
	}
#else
	private void HandleWheel(object sender, MouseWheelEventArgs e)
	{
		if (Keyboard.Modifiers != ModifierKeys.None || e.Delta == 0 || !MotionPreference.AreAnimationsEnabled)
			return;

		Glide(-e.Delta / 120.0 * LinesPerNotch * _editor.TextArea.TextView.DefaultLineHeight);
		e.Handled = true;
	}

	private double CurrentOffset => _editor.VerticalOffset;

	private void ScrollTo(double offset) => _editor.ScrollToVerticalOffset(offset);
#endif // AVALONIA

	private void Glide(double distance)
	{
		double furthest = Math.Max(0.0, _editor.ExtentHeight - _editor.ViewportHeight);
		double start = _timer.IsRunning ? _target : CurrentOffset;

		_target = Math.Clamp(start + distance, 0.0, furthest);

		if (_timer.IsRunning)
			return;

		_current = CurrentOffset;
		_lastFrame = _clock.Elapsed;

		_timer.Start();
	}

	private void HandleFrame()
	{
		TimeSpan now = _clock.Elapsed;
		double seconds = (now - _lastFrame).TotalSeconds;

		_lastFrame = now;
		_current += (_target - _current) * (1.0 - Math.Exp(-seconds / GlideSeconds));

		if (Math.Abs(_target - _current) < 0.5)
		{
			_current = _target;
			_timer.Stop();
		}

		ScrollTo(_current);
	}
}
