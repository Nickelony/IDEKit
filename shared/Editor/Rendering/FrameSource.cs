using System.Diagnostics;
#if AVALONIAEDIT
using Avalonia.Threading;
#else
using System.Windows.Threading;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Rendering;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Rendering;

#endif

/// <summary>Reports the time that passed since the previous frame while it runs, on the thread that created it.</summary>
/// <remarks>
/// A frame arrives later than its interval while the machine is busy, so an animation advances by the reported time and never by a count of frames.
/// </remarks>
internal sealed class FrameSource
{
	private static readonly TimeSpan s_interval = TimeSpan.FromMilliseconds(16);

	private readonly DispatcherTimer _timer;
	private readonly Action<TimeSpan> _frame;
	private readonly Stopwatch _stopwatch = new();

	private TimeSpan _lastFrame;

	/// <param name="frame">The work of one frame, which receives the time since the previous frame.</param>
	internal FrameSource(Action<TimeSpan> frame)
	{
		_frame = frame;

		_timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = s_interval };
		_timer.Tick += (_, _) => HandleTick();
	}

	/// <summary>Whether frames are being reported.</summary>
	internal bool IsRunning => _timer.IsEnabled;

	/// <summary>Starts reporting frames; a source that runs already keeps its time.</summary>
	internal void Start()
	{
		if (_timer.IsEnabled)
			return;

		_stopwatch.Restart();
		_lastFrame = TimeSpan.Zero;

		_timer.Start();
	}

	/// <summary>Stops reporting frames.</summary>
	internal void Stop() => _timer.Stop();

	private void HandleTick()
	{
		TimeSpan now = _stopwatch.Elapsed;
		TimeSpan elapsed = now - _lastFrame;

		_lastFrame = now;
		_frame(elapsed);
	}
}
