#if AVALONIAEDIT
using Avalonia.Threading;
#else
using System.Windows.Threading;
#endif

namespace Nickelony.Samples;

/// <summary>Calls back once for each frame of an animation while it runs, on the thread that created it.</summary>
internal sealed class SampleFrameTimer
{
	private readonly DispatcherTimer _timer;

	/// <param name="tick">The work of one frame.</param>
	internal SampleFrameTimer(Action tick)
	{
		_timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
		_timer.Tick += (_, _) => tick();
	}

	internal bool IsRunning => _timer.IsEnabled;

	internal void Start()
	{
		if (!_timer.IsEnabled)
			_timer.Start();
	}

	internal void Stop() => _timer.Stop();
}
