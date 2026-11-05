using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class ProviderContextTests
{
	[TestMethod]
	public async Task Observe_ConnectionFailure_LogsDebugForTheOperation()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var faultedTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		faultedTask.SetException(new IOException("Simulated connection failure."));

		Observe(logger, faultedTask.Task, "Connection operation");

		await WaitForLogAsync(logger, "Connection operation").ConfigureAwait(false);

		string log = logger.Logs.Single();

		Assert.IsTrue(log.StartsWith("Debug|", StringComparison.Ordinal), log);
		Assert.IsTrue(log.Contains("Connection operation", StringComparison.Ordinal), log);
		Assert.IsTrue(log.Contains("Simulated connection failure.", StringComparison.Ordinal), log);
	}

	[TestMethod]
	public async Task Observe_UnexpectedFailure_LogsWarningForTheOperation()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		var faultedTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		faultedTask.SetException(new InvalidOperationException("Simulated unexpected failure."));

		Observe(logger, faultedTask.Task, "Unexpected operation");

		await WaitForLogAsync(logger, "Unexpected operation").ConfigureAwait(false);

		string log = logger.Logs.Single();

		Assert.IsTrue(log.StartsWith("Warn|", StringComparison.Ordinal), log);
		Assert.IsTrue(log.Contains("Unexpected operation", StringComparison.Ordinal), log);
		Assert.IsTrue(log.Contains("Simulated unexpected failure.", StringComparison.Ordinal), log);
	}

	[TestMethod]
	public async Task Observe_CanceledTask_IsSilent()
	{
		using var logger = new RecordingLogger(LogLevel.Trace);

		var canceledTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var sentinelTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		canceledTask.SetCanceled(TestContext.CancellationToken);
		sentinelTask.SetException(new InvalidOperationException("Sentinel failure."));

		ProviderContext context = Observe(logger, canceledTask.Task, "Canceled operation");

		context.ObserveBackgroundTask(sentinelTask.Task, "Sentinel operation");

		await WaitForLogAsync(logger, "Sentinel operation").ConfigureAwait(false);
		await WaitForObserversAsync(context).ConfigureAwait(false);

		Assert.DoesNotContain(
			log => log.Contains("Canceled operation", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task Observe_DisposedTask_IsSilent()
	{
		using var logger = new RecordingLogger(LogLevel.Trace);

		var disposedTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var sentinelTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		disposedTask.SetException(new ObjectDisposedException("Simulated disposed object."));
		sentinelTask.SetException(new InvalidOperationException("Sentinel failure."));

		ProviderContext context = TestProviderContext.Create(client: null, logger);

		context.Disposal.Signal();
		context.ObserveBackgroundTask(disposedTask.Task, "Disposed operation");

		// The sentinel runs on a live context, because a disposing one may log nothing for any fault.
		ProviderContext liveContext = Observe(logger, sentinelTask.Task, "Sentinel operation");

		await WaitForLogAsync(logger, "Sentinel operation").ConfigureAwait(false);
		await WaitForObserversAsync(context).ConfigureAwait(false);
		await WaitForObserversAsync(liveContext).ConfigureAwait(false);

		Assert.DoesNotContain(
			log => log.Contains("Disposed operation", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task Observe_ADisposedObjectWhileTheProviderIsLive_LogsDebugForTheOperation()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var faultedTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		faultedTask.SetException(new ObjectDisposedException("Simulated disposed client."));

		Observe(logger, faultedTask.Task, "Disposed client operation");

		await WaitForLogAsync(logger, "Disposed client operation").ConfigureAwait(false);

		string log = logger.Logs.Single();

		Assert.IsTrue(log.StartsWith("Debug|", StringComparison.Ordinal), log);
	}

	[TestMethod]
	public async Task Observe_SuccessfulTask_IsSilent()
	{
		using var logger = new RecordingLogger(LogLevel.Trace);

		var successfulTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var sentinelTask = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		successfulTask.SetResult(true);
		sentinelTask.SetException(new InvalidOperationException("Sentinel failure."));

		ProviderContext context = Observe(logger, successfulTask.Task, "Successful operation");

		context.ObserveBackgroundTask(sentinelTask.Task, "Sentinel operation");

		await WaitForLogAsync(logger, "Sentinel operation").ConfigureAwait(false);
		await WaitForObserversAsync(context).ConfigureAwait(false);

		Assert.DoesNotContain(
			log => log.Contains("Successful operation", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	private static ProviderContext Observe(ILogger logger, Task task, string operation)
	{
		ProviderContext context = TestProviderContext.Create(client: null, logger);
		context.ObserveBackgroundTask(task, operation);

		return context;
	}

	private static Task WaitForObserversAsync(ProviderContext context)
	{
		return TestPolling.UntilAsync(
			() => context.PendingBackgroundTaskCount == 0,
			TestPolling.DefaultTimeout,
			"The observers of the background tasks did not finish."
		);
	}

	private static async Task WaitForLogAsync(RecordingLogger logger, string operationName)
	{
		bool observed = await TestPolling
			.ForConditionAsync(() => logger.Logs.Any(log => log.Contains(operationName, StringComparison.Ordinal)), TimeSpan.FromSeconds(2))
			.ConfigureAwait(false);

		if (!observed)
			Assert.Fail($"Expected a log entry for '{operationName}'. Captured: {string.Join(Environment.NewLine, logger.Logs)}");
	}

	public required TestContext TestContext { get; set; }
}
