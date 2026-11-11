using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>A dispatcher that counts the callbacks posted to it and runs each of them inline.</summary>
internal sealed class RecordingUiDispatcher : IUiDispatcher
{
	/// <summary>The number of callbacks posted so far.</summary>
	public int PostCount { get; private set; }

	public bool CheckAccess() => true;

	public void VerifyAccess() { }

	public void Invoke(Action callback) => callback();

	public TResult Invoke<TResult>(Func<TResult> callback) => callback();

	public Task InvokeAsync(Action callback)
	{
		callback();
		return Task.CompletedTask;
	}

	public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal)
	{
		PostCount++;
		callback();
	}

	public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException("The store schedules nothing.");
}
