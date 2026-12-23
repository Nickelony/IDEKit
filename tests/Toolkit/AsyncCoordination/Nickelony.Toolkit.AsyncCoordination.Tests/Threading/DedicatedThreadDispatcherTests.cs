namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the dispatcher over a thread of its own: the work reaches that thread in order, a call from another thread
/// marshals to it, a scheduled callback runs there unless its handle was disposed, and disposal stops the thread
/// and rejects later work as the contract allows.
/// </summary>
[TestClass]
public sealed class DedicatedThreadDispatcherTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10.0);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task Post_RunsTheCallbackOnTheDispatcherThread()
	{
		using var dispatcher = new DedicatedThreadDispatcher("post-test");
		var ran = new TaskCompletionSource<(int ThreadId, string? Name)>();

		dispatcher.Post(() => ran.SetResult((Environment.CurrentManagedThreadId, Thread.CurrentThread.Name)));

		(int threadId, string? name) = await ran.Task.WaitAsync(s_timeout);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, threadId);
		Assert.AreEqual("post-test", name);
	}

	[TestMethod]
	public async Task Post_RunsTheCallbacksInTheOrderTheyWerePosted()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		List<int> order = [];
		var done = new TaskCompletionSource();

		for (int i = 0; i < 20; i++)
		{
			int value = i;
			dispatcher.Post(() => order.Add(value));
		}

		dispatcher.Post(done.SetResult);
		await done.Task.WaitAsync(s_timeout);

		Assert.AreSequenceEqual([.. Enumerable.Range(0, 20)], [.. order]);
	}

	[TestMethod]
	public async Task QueuedWork_RunsInTheFlowOfItsCallerAndLeavesNothingBehind()
	{
		using var owner = new DedicatedThreadDispatcher();
		IUiDispatcher dispatcher = owner;
		var flowing = new AsyncLocal<string?> { Value = "first" };
		var posted = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);

		dispatcher.Post(() =>
		{
			posted.SetResult(flowing.Value);
			flowing.Value = "set by the work";
		});

		Assert.AreEqual("first", await posted.Task.WaitAsync(TestContext.CancellationToken));

		flowing.Value = "second";
		Assert.AreEqual("second", dispatcher.Invoke(() => flowing.Value));
		Assert.AreEqual("second", await dispatcher.InvokeAsync(() => flowing.Value, TestContext.CancellationToken));

		Task<string?> suppressed;

		using (ExecutionContext.SuppressFlow())
			suppressed = dispatcher.InvokeAsync(() => flowing.Value, TestContext.CancellationToken);

		Assert.IsNull(await suppressed, "Code that suppressed its flow brings nothing along.");
	}

	[TestMethod]
	public void CheckAccess_IsTrueOnTheDispatcherThreadOnly()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		bool onDispatcherThread = dispatcher.Invoke(dispatcher.CheckAccess);

		Assert.IsTrue(onDispatcherThread);
		Assert.IsFalse(dispatcher.CheckAccess());
	}

	[TestMethod]
	public void VerifyAccess_FromAnotherThread_Throws()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		Assert.ThrowsExactly<InvalidOperationException>(dispatcher.VerifyAccess);

		dispatcher.Invoke(dispatcher.VerifyAccess);
	}

	[TestMethod]
	public void Invoke_FromAnotherThread_RunsOnTheDispatcherThreadAndReturnsTheResult()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		int threadId = dispatcher.Invoke(() => Environment.CurrentManagedThreadId);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, threadId);
		Assert.AreEqual(threadId, dispatcher.Invoke(() => Environment.CurrentManagedThreadId));
	}

	[TestMethod]
	public void Invoke_OnTheDispatcherThread_RunsInline()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		int nested = dispatcher.Invoke(() => dispatcher.Invoke(() => Environment.CurrentManagedThreadId) - Environment.CurrentManagedThreadId);

		Assert.AreEqual(0, nested);
	}

	[TestMethod]
	public async Task InvokeAsync_WithATokenCanceledBeforeTheCall_SkipsTheCallbackAndCancelsTheTask()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		bool ran = false;

		await Assert.ThrowsAsync<TaskCanceledException>(() =>
			dispatcher.InvokeAsync(
				() =>
				{
					ran = true;
				},

				canceled.Token
			)
		);

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public async Task InvokeAsync_WithATokenCanceledWhileTheCallbackRuns_TheTaskTakesTheFaultOfTheCallback()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var release = new ManualResetEventSlim();
		using var cancellation = new CancellationTokenSource();

		var started = new TaskCompletionSource();

		Task call = dispatcher.InvokeAsync(
			() =>
			{
				started.SetResult();
				release.Wait(s_timeout);

				throw new InvalidOperationException("from the callback");
			},

			cancellation.Token
		);

		await started.Task.WaitAsync(s_timeout);
		await cancellation.CancelAsync();

		Assert.IsFalse(call.IsCompleted, "The callback already runs, so the token ends nothing.");

		release.Set();

		InvalidOperationException failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => call.WaitAsync(s_timeout));

		Assert.AreEqual("from the callback", failure.Message);
	}

	[TestMethod]
	public async Task InvokeAsync_WithATokenCanceledWhileTheCallbackRuns_TheTaskCompletesWhenTheCallbackReturns()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var release = new ManualResetEventSlim();
		using var cancellation = new CancellationTokenSource();

		var started = new TaskCompletionSource();
		int ran = 0;

		Task call = dispatcher.InvokeAsync(
			() =>
			{
				started.SetResult();
				release.Wait(s_timeout);

				ran++;
			},

			cancellation.Token
		);

		await started.Task.WaitAsync(s_timeout);
		await cancellation.CancelAsync();

		release.Set();

		await call.WaitAsync(s_timeout);

		Assert.AreEqual(1, ran);
	}

	[TestMethod]
	public async Task InvokeAsync_WithATokenCanceledWhileTheThreadIsBusy_CancelsTheTaskAtOnceAndSkipsTheCallback()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var release = new ManualResetEventSlim();
		using var cancellation = new CancellationTokenSource();

		var busy = new TaskCompletionSource();

		dispatcher.Post(() =>
		{
			busy.SetResult();
			release.Wait(s_timeout);
		});

		await busy.Task.WaitAsync(s_timeout);

		bool ran = false;

		Task queued = dispatcher.InvokeAsync(
			() =>
			{
				ran = true;
			},

			cancellation.Token
		);

		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<TaskCanceledException>(() => queued.WaitAsync(s_timeout));

		release.Set();

		var drained = new TaskCompletionSource();

		dispatcher.Post(drained.SetResult);
		await drained.Task.WaitAsync(s_timeout);

		Assert.IsFalse(ran, "The thread skipped the callback of the canceled call when it reached it.");
	}

	[TestMethod]
	public async Task InvokeAsync_CompletesAfterTheCallbackRan_AndFaultsWhenItThrows()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		bool ran = false;

		await dispatcher.InvokeAsync(() => ran = true).WaitAsync(s_timeout);

		Assert.IsTrue(ran);

		await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.InvokeAsync(() => throw new InvalidOperationException("boom")));
	}

	[TestMethod]
	public async Task AnAwaitContinuation_ResumesOnTheDispatcherThread()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		var resumed = new TaskCompletionSource<(int Before, int After)>();

		dispatcher.Post(async () =>
		{
			int before = Environment.CurrentManagedThreadId;
			await Task.Delay(20);
			resumed.SetResult((before, Environment.CurrentManagedThreadId));
		});

		(int before, int after) = await resumed.Task.WaitAsync(s_timeout);

		Assert.AreEqual(before, after);
	}

	[TestMethod]
	public async Task Schedule_RunsTheCallbackOnTheDispatcherThreadAfterTheDelay()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		var ran = new TaskCompletionSource<int>();

		using IDisposable handle = dispatcher.Schedule(TimeSpan.FromMilliseconds(30.0), () => ran.SetResult(Environment.CurrentManagedThreadId));

		int threadId = await ran.Task.WaitAsync(s_timeout);

		Assert.AreNotEqual(Environment.CurrentManagedThreadId, threadId);
	}

	[TestMethod]
	public async Task Schedule_ADisposedHandle_CancelsTheCallback()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		bool ran = false;

		IDisposable handle = dispatcher.Schedule(TimeSpan.FromMilliseconds(50.0), () => ran = true);

		handle.Dispose();
		await Task.Delay(200);

		// The queue is empty again once a marker posted now has run, so a canceled callback would have run before it.
		dispatcher.Invoke(() => { });

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public void Schedule_NegativeDelay_Throws()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => dispatcher.Schedule(TimeSpan.FromMilliseconds(-1.0), () => { }));
	}

	[TestMethod]
	public async Task Dispose_RunsTheWorkQueuedBeforeIt_ThenRejectsLaterWork()
	{
		var dispatcher = new DedicatedThreadDispatcher();

		bool queuedRan = false;
		bool laterRan = false;

		dispatcher.Post(() => Thread.Sleep(50));
		dispatcher.Post(() => queuedRan = true);

		dispatcher.Dispose();

		dispatcher.Post(() => laterRan = true);

		Assert.IsTrue(queuedRan);
		Assert.Throws<OperationCanceledException>(() => dispatcher.Invoke(() => { }));
		Assert.Throws<OperationCanceledException>(() => dispatcher.Invoke(() => 1));
		await Assert.ThrowsAsync<TaskCanceledException>(() => dispatcher.InvokeAsync(() => { }));
		Assert.IsFalse(laterRan);
	}

	[TestMethod]
	public void Dispose_ACallbackThatDisposesTheDispatcher_DoesNotWaitForItself()
	{
		var dispatcher = new DedicatedThreadDispatcher();

		dispatcher.Invoke(dispatcher.Dispose);

		Assert.Throws<OperationCanceledException>(() => dispatcher.Invoke(() => { }));
	}

	[TestMethod]
	public void Dispose_Twice_DoesNothingTheSecondTime()
	{
		var dispatcher = new DedicatedThreadDispatcher();

		dispatcher.Dispose();
		dispatcher.Dispose();
	}

	[TestMethod]
	public void Schedule_ADelayThatEndsAfterTheDisposal_DropsTheCallback()
	{
		var dispatcher = new DedicatedThreadDispatcher();
		bool ran = false;

		dispatcher.Schedule(TimeSpan.FromMilliseconds(50.0), () => ran = true);
		dispatcher.Dispose();

		Thread.Sleep(200);

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public async Task Dispose_AnAwaitThatCompletesAfterIt_DropsTheContinuationWithoutAFault()
	{
		var dispatcher = new DedicatedThreadDispatcher();
		var gate = new TaskCompletionSource();
		var captured = new TaskCompletionSource<SynchronizationContext?>();
		var continued = new TaskCompletionSource();

		dispatcher.Post(async () =>
		{
			captured.SetResult(SynchronizationContext.Current);
			await gate.Task;
			continued.SetResult();
		});

		SynchronizationContext? context = await captured.Task.WaitAsync(s_timeout);

		Assert.IsNotNull(context);

		dispatcher.Dispose();

		// The post of an await continuation that runs after the disposal must not throw: the runtime rethrows it on the thread pool, which ends the process.
		context.Post(_ => continued.TrySetResult(), state: null);

		gate.SetResult();

		await Task.Delay(200);

		Assert.IsFalse(continued.Task.IsCompleted);
	}

	[TestMethod]
	public void Dispose_ASendToTheCapturedContext_ThrowsInsteadOfWaiting()
	{
		var dispatcher = new DedicatedThreadDispatcher();
		SynchronizationContext? context = dispatcher.Invoke(() => SynchronizationContext.Current);

		Assert.IsNotNull(context);

		dispatcher.Dispose();

		Assert.Throws<InvalidOperationException>(() => context.Send(_ => { }, state: null));
	}

	[TestMethod]
	public void Constructor_EmptyThreadName_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => new DedicatedThreadDispatcher(threadName: string.Empty));

	[TestMethod]
	public void NullCallbacks_Throw()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Post(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Invoke((Action)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Invoke((Func<int>)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.InvokeAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Schedule(TimeSpan.Zero, null!));
	}
}
