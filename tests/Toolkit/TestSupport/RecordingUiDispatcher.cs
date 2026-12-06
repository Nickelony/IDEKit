using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Testing;

/// <summary>A dispatcher that counts the callbacks posted to it and runs each of them inline.</summary>
internal sealed class RecordingUiDispatcher : IUiDispatcher
{
	/// <summary>The number of callbacks posted so far.</summary>
	public int PostCount { get; private set; }

	/// <summary>The number of calls of the void <c>InvokeAsync</c> so far, a call that a canceled token skipped included.</summary>
	public int InvokeAsyncCount { get; private set; }

	public bool CheckAccess() => true;

	public void VerifyAccess() { }

	public void Invoke(Action callback) => callback();

	public TResult Invoke<TResult>(Func<TResult> callback) => callback();

	public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
	{
		InvokeAsyncCount++;

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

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
