using Microsoft.Extensions.Logging;
using Nickelony.Testing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers how the Output tab of the sample receives the warnings and the errors that the libraries log.
/// </summary>
[TestClass]
public sealed class SampleOutputLoggerTests
{
	[TestMethod]
	public void Log_ALineFromTheUiThreadAfterALineFromAPoolThread_ReachesTheTabInTheOrderOfTheCalls()
	{
		var dispatcher = new QueueingDispatcher();

		using var inner = new RecordingLogger();

		var statusBar = new SampleStatusBar();
		var output = new SampleOutputLog(statusBar);
		var lines = new List<string>();

		output.OutputChanged += (_, e) => lines.Add(e.Output);

		ILogger logger = new SampleOutputLogger(inner, output, dispatcher);

		dispatcher.IsOnUiThread = false;
		logger.LogWarning("from a pool thread");

		dispatcher.IsOnUiThread = true;
		logger.LogError("from the UI thread");

		dispatcher.RunQueued();

		string text = lines[^1];

		Assert.IsLessThan(text.IndexOf("from the UI thread", StringComparison.Ordinal), text.IndexOf("from a pool thread", StringComparison.Ordinal));
		Assert.Contains("warning: from a pool thread", text);
		Assert.Contains("error: from the UI thread", text);
	}

	[TestMethod]
	public void Log_BelowAWarning_ReachesTheOtherLoggerAndNotTheTab()
	{
		var dispatcher = new QueueingDispatcher();
		using var inner = new RecordingLogger();
		var output = new SampleOutputLog(new SampleStatusBar());

		int changes = 0;

		output.OutputChanged += (_, _) => changes++;

		ILogger logger = new SampleOutputLogger(inner, output, dispatcher);

		logger.LogInformation("a trace of the server");
		logger.LogWarning("a rejected request");
		dispatcher.RunQueued();

		Assert.AreEqual(1, changes);
		Assert.AreSequenceEqual(["a trace of the server", "a rejected request"], inner.Messages);
	}

	// A dispatcher that keeps the posted work until a test runs it, and answers whether the caller is on its thread as the test says.
	private sealed class QueueingDispatcher : IUiDispatcher
	{
		private readonly Queue<Action> _queued = new();

		public bool IsOnUiThread { get; set; }

		public bool CheckAccess() => IsOnUiThread;

		public void VerifyAccess() { }

		public void Invoke(Action callback) => callback();

		public TResult Invoke<TResult>(Func<TResult> callback) => callback();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
				return Task.FromCanceled(cancellationToken);

			callback();
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _queued.Enqueue(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();

		public void RunQueued()
		{
			while (_queued.Count > 0)
				_queued.Dequeue()();
		}
	}
}
