#if AVALONIA
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else
using Nickelony.Toolkit.Theming.Wpf;

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif // AVALONIA

/// <summary>
/// Eases a value between 0 and 1 over a duration, so a drawn surface can fade a part of itself in and out.
/// </summary>
/// <remarks>
/// <para>
/// The value follows a smoothstep curve of the time that a <see cref="FrameSource"/> reports, in both directions,
/// and a fade that turns back continues from the value it reached. A fade whose duration is zero, or that starts
/// while <see cref="MotionPreference.AreAnimationsEnabled"/> is <see langword="false"/>, jumps to its end
/// value instead.
/// </para>
/// <para>
/// The frame source runs only while a fade does, so a surface that does not fade costs nothing between its fades.
/// </para>
/// </remarks>
internal sealed class FadeTransition
{
	private readonly Action _changed;

	private FrameSource? _frames;
	private TimeSpan _duration;

	private double _progress;
	private double _direction;

	/// <param name="changed">The work to do after the value changed, such as asking the surface to draw again.</param>
	internal FadeTransition(Action changed) => _changed = changed;

	/// <summary>The eased value from <c>0</c>, hidden, to <c>1</c>, shown.</summary>
	internal double Value => _progress * _progress * (3.0 - (2.0 * _progress));

	/// <summary>Whether a fade is under way.</summary>
	internal bool IsRunning => _direction != 0.0;

	/// <summary>Fades toward shown or hidden, starting from the current value.</summary>
	/// <param name="visible">
	/// <see langword="true"/> to fade toward <c>1</c>; otherwise, <see langword="false"/> to fade toward <c>0</c>.
	/// </param>
	/// <param name="duration">The time of a full fade from one end to the other.</param>
	internal void FadeTo(bool visible, TimeSpan duration)
	{
		double target = visible ? 1.0 : 0.0;
		double direction = visible ? 1.0 : -1.0;

		if (_progress == target)
		{
			Stop();
			return;
		}

		if (_direction == direction)
			return;

		if (duration <= TimeSpan.Zero || !MotionPreference.AreAnimationsEnabled)
		{
			Jump(target);
			return;
		}

		_duration = duration;
		_direction = direction;

		_frames ??= new FrameSource(Advance);
		_frames.Start();
	}

	/// <summary>Ends any fade at once and sets the progress.</summary>
	/// <param name="progress">The progress from <c>0</c> to <c>1</c>.</param>
	internal void Jump(double progress)
	{
		Stop();

		if (_progress == progress)
			return;

		_progress = progress;
		_changed();
	}

	/// <summary>
	/// Moves the fade on by the time of a frame; the frame source calls it, and a test calls it to pass time
	/// without waiting.
	/// </summary>
	/// <param name="elapsed">The time since the previous frame.</param>
	internal void Advance(TimeSpan elapsed)
	{
		if (_direction == 0.0)
			return;

		_progress = Math.Clamp(_progress + (_direction * elapsed.TotalSeconds / _duration.TotalSeconds), 0.0, 1.0);

		if (_progress is 0.0 or 1.0)
			Stop();

		_changed();
	}

	private void Stop()
	{
		_direction = 0.0;
		_frames?.Stop();
	}
}
