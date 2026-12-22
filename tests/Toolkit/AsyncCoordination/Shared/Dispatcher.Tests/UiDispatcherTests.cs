using System.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia.Threading;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.Toolkit.AsyncCoordination.Avalonia.Tests;

#else
using System.Windows.Threading;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.Toolkit.AsyncCoordination.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the adapter that maps the neutral dispatcher interface and its priorities onto the dispatcher
/// of the UI toolkit: the argument guards, the thread rules, the priority mapping, the scheduled callbacks,
/// and posting from another thread.
/// </summary>
/// <remarks>
/// The callbacks that must bind to the void overloads are block-bodied, because an expression-bodied assignment binds
/// to the generic overload.
/// </remarks>
[STATestClass]
public sealed class UiDispatcherTests
{
#if AVALONIA
	private static Dispatcher ToolkitDispatcher => Dispatcher.UIThread;
#else
	private static Dispatcher ToolkitDispatcher => Dispatcher.CurrentDispatcher;
#endif

	[TestMethod]
	public void From_NullDispatcher_ThrowsArgumentNullException() => Assert.ThrowsExactly<ArgumentNullException>(() => UiDispatcher.From(null!));

	[TestMethod]
	public void FromCurrent_AdaptsTheCurrentThreadsDispatcher()
	{
		var dispatcher = UiDispatcher.FromCurrent();

		Assert.IsTrue(dispatcher.CheckAccess());
		dispatcher.VerifyAccess();
	}

#if !AVALONIA
	[TestMethod]
	public void FromCurrent_OnAThreadPoolThreadWithNoDispatcher_ThrowsInvalidOperationException()
	{
		// A dispatcher stays attached to its pool thread, so a thread that an earlier test gave one is held busy
		// until a thread without one runs the check.
		var release = new ManualResetEventSlim();

		Exception? failure = null;
		bool checkedOnACleanThread = false;

		try
		{
			for (int attempt = 0; attempt < 64 && !checkedOnACleanThread; attempt++)
			{
				var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

				_ = ThreadPool.QueueUserWorkItem(_ =>
				{
					if (Dispatcher.FromThread(Thread.CurrentThread) is not null)
					{
						completion.SetResult(false);
						release.Wait();

						return;
					}

					failure = Capture(static () => UiDispatcher.FromCurrent());
					completion.SetResult(true);
				});

				checkedOnACleanThread = completion.Task.GetAwaiter().GetResult();
			}
		}
		finally
		{
			release.Set();
		}

		if (!checkedOnACleanThread)
			Assert.Inconclusive("Every pool thread that ran the check already owned a dispatcher.");

		InvalidOperationException exception = Assert.IsInstanceOfType<InvalidOperationException>(failure);

		Assert.Contains("UI thread", exception.Message);
	}

	[TestMethod]
	public void FromCurrent_OnAThreadPoolThreadThatOwnsADispatcher_AdaptsIt()
	{
		var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		_ = ThreadPool.QueueUserWorkItem(_ =>
		{
			try
			{
				_ = Dispatcher.CurrentDispatcher;
				completion.SetResult(UiDispatcher.FromCurrent().CheckAccess());
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		});

		Assert.IsTrue(completion.Task.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void FromCurrent_OnADedicatedThreadWithNoDispatcherYet_AdaptsTheDispatcherItCreates()
	{
		bool hasAccess = RunOnAnotherThread(static () => UiDispatcher.FromCurrent().CheckAccess());
		Assert.IsTrue(hasAccess);
	}
#endif // !AVALONIA

	[TestMethod]
	public void Members_NullCallback_ThrowArgumentNullException()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Invoke((Action)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Invoke((Func<int>)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.InvokeAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.InvokeAsync((Func<int>)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Post(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => dispatcher.Schedule(TimeSpan.Zero, null!));
	}

	[TestMethod]
	public void Schedule_NegativeDelay_ThrowsArgumentOutOfRangeException()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			dispatcher.Schedule(TimeSpan.FromMilliseconds(-1.0), static () => { })
		);

		Assert.AreEqual("delay", exception.ParamName);
	}

	[TestMethod]
	public void CheckAccess_IsTrueOnTheDispatcherThreadAndFalseOnAnotherThread()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool onAnotherThread = RunOnAnotherThread(dispatcher.CheckAccess);

		Assert.IsTrue(dispatcher.CheckAccess());
		Assert.IsFalse(onAnotherThread);
	}

	[TestMethod]
	public void VerifyAccess_OnAnotherThread_ThrowsInvalidOperationException()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		dispatcher.VerifyAccess();

		Exception? failure = RunOnAnotherThread(() => Capture(dispatcher.VerifyAccess));

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
	}

	[TestMethod]
	public void Invoke_OnTheDispatcherThread_RunsInlineAndReturnsTheResult()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;

		dispatcher.Invoke(() =>
		{
			ran = true;
		});

		Assert.IsTrue(ran);
		Assert.AreEqual(42, dispatcher.Invoke(static () => 42));
	}

	[TestMethod]
	public void Invoke_FromAnotherThread_RunsOnTheDispatcherThreadAndWaitsForIt()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;
		int runThreadId = 0;

		Task<bool> caller = StartOnAnotherThread(() =>
		{
			dispatcher.Invoke(() =>
			{
				runThreadId = Environment.CurrentManagedThreadId;
			});

			return true;
		});

		// The caller blocks in the void overload until this thread pumps; a short sleep does not pump.
		Thread.Sleep(50);

		Assert.IsFalse(caller.IsCompleted);
		Assert.AreEqual(0, runThreadId);

		PumpUntil(() => caller.IsCompleted);

		Assert.AreEqual(dispatcherThreadId, runThreadId);
	}

#if !AVALONIA
	[TestMethod]
	public void Invoke_AfterTheDispatcherShutDown_ThrowsOperationCanceledExceptionAndNeverRunsTheCallback()
	{
		var dispatcher = UiDispatcher.From(StartAndShutDownDispatcherThread());

		bool ran = false;

		Exception? failure = Capture(() =>
		{
			dispatcher.Invoke(() =>
			{
				ran = true;
			});
		});

		Assert.IsInstanceOfType<OperationCanceledException>(failure);
		Assert.IsFalse(ran);
	}

	[TestMethod]
	public void Invoke_WithAResultAfterTheDispatcherShutDown_ThrowsOperationCanceledExceptionAndNeverRunsTheCallback()
	{
		var dispatcher = UiDispatcher.From(StartAndShutDownDispatcherThread());

		bool ran = false;

		Exception? failure = Capture(() =>
		{
			_ = dispatcher.Invoke(() =>
			{
				ran = true;
				return 42;
			});
		});

		Assert.IsInstanceOfType<OperationCanceledException>(failure);
		Assert.IsFalse(ran);
	}
#endif // !AVALONIA

	[TestMethod]
	public void Invoke_FromAnotherThreadWithAResult_ReturnsItToTheCaller()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;

		Task<int> caller = StartOnAnotherThread(() => dispatcher.Invoke(static () => Environment.CurrentManagedThreadId));

		Thread.Sleep(50);

		Assert.IsFalse(caller.IsCompleted);

		PumpUntil(() => caller.IsCompleted);

		Assert.AreEqual(dispatcherThreadId, caller.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void InvokeAsync_FromAnotherThread_RunsInTheFlowOfItsCaller()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);
		var flowing = new AsyncLocal<string?>();

		Task<string?> caller = StartOnAnotherThread<string?>(() =>
		{
			flowing.Value = "caller";
			return dispatcher.InvokeAsync(() => flowing.Value).GetAwaiter().GetResult();
		});

		PumpUntil(() => caller.IsCompleted);

		Assert.AreEqual("caller", caller.GetAwaiter().GetResult());
		Assert.IsNull(flowing.Value, "The value stays with the caller and does not reach the dispatcher thread.");
	}

	[TestMethod]
	public void InvokeAsync_OnTheDispatcherThread_RunsInlineAndFaultsTheTaskOnAFailure()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;

		Task completed = dispatcher.InvokeAsync(() =>
		{
			ran = true;
		});

		Task faulted = dispatcher.InvokeAsync(static () => throw new FormatException("Failed inline."));

		Assert.IsTrue(ran);
		Assert.IsTrue(completed.IsCompletedSuccessfully);
		Assert.IsTrue(faulted.IsFaulted);
		Assert.IsInstanceOfType<FormatException>(faulted.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsync_FromAnotherThread_CompletesAfterTheDispatcherThreadRunsIt()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;
		int runThreadId = 0;

		Task invocation = RunOnAnotherThread(() =>
			dispatcher.InvokeAsync(() =>
			{
				runThreadId = Environment.CurrentManagedThreadId;
			})
		);

		Assert.IsFalse(invocation.IsCompleted);
		Assert.AreEqual(0, runThreadId);

		PumpUntil(() => invocation.IsCompleted);

		Assert.AreEqual(dispatcherThreadId, runThreadId);
	}

	[TestMethod]
	public void InvokeAsync_WithATokenCanceledBeforeTheCall_SkipsTheCallbackAndCancelsTheTask()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);
		using var canceled = new CancellationTokenSource();

		canceled.Cancel();

		bool ranInline = false;
		bool ranQueued = false;

		Task inline = dispatcher.InvokeAsync(
			() =>
			{
				ranInline = true;
			},

			canceled.Token
		);

		Task queued = RunOnAnotherThread(() =>
			dispatcher.InvokeAsync(
				() =>
				{
					ranQueued = true;
				},

				canceled.Token
			)
		);

		PumpUntil(() => queued.IsCompleted);

		Assert.IsTrue(inline.IsCanceled, "A call on the dispatcher thread checks the token before it runs the callback.");
		Assert.IsTrue(queued.IsCanceled);
		Assert.IsFalse(ranInline);
		Assert.IsFalse(ranQueued);
	}

	[TestMethod]
	public void InvokeAsync_WithATokenCanceledWhileQueued_CancelsTheTaskAndSkipsTheCallback()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);
		using var cancellation = new CancellationTokenSource();

		bool ran = false;

		Task queued = RunOnAnotherThread(() =>
			dispatcher.InvokeAsync(
				() =>
				{
					ran = true;
				},

				cancellation.Token
			)
		);

		cancellation.Cancel();
		PumpUntil(() => queued.IsCompleted);

		Assert.IsTrue(queued.IsCanceled);
		Assert.IsFalse(ran, "The pump never ran the callback of the canceled call.");
	}

	[TestMethod]
	public void InvokeAsyncOfT_OnTheDispatcherThread_RunsInlineAndReturnsTheValueOrTheFault()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		Task<int> completed = dispatcher.InvokeAsync(() => 42);
		Task<int> faulted = dispatcher.InvokeAsync<int>(static () => throw new FormatException("Failed inline."));

		Assert.IsTrue(completed.IsCompletedSuccessfully);
		Assert.AreEqual(42, completed.Result);
		Assert.IsTrue(faulted.IsFaulted);
		Assert.IsInstanceOfType<FormatException>(faulted.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsyncOfT_FromAnotherThread_CompletesWithTheValueOfTheDispatcherThread()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;

		Task<int> invocation = RunOnAnotherThread(() => dispatcher.InvokeAsync(() => Environment.CurrentManagedThreadId));

		Assert.IsFalse(invocation.IsCompleted);

		PumpUntil(() => invocation.IsCompleted);

		Assert.AreEqual(dispatcherThreadId, invocation.Result);
	}

	[TestMethod]
	public void InvokeAsyncOfT_WithATokenCanceledBeforeTheCall_SkipsTheCallbackAndCancelsTheTask()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);
		using var canceled = new CancellationTokenSource();

		canceled.Cancel();

		int calls = 0;

		Task<int> inline = dispatcher.InvokeAsync(() => ++calls, canceled.Token);
		Task<int> queued = RunOnAnotherThread(() => dispatcher.InvokeAsync(() => ++calls, canceled.Token));

		PumpUntil(() => queued.IsCompleted);

		Assert.IsTrue(inline.IsCanceled);
		Assert.IsTrue(queued.IsCanceled);
		Assert.AreEqual(0, calls);
	}

	[TestMethod]
	public void Post_FromAnotherThread_RunsOnTheDispatcherThreadOnceItPumps()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;
		int runThreadId = 0;

		RunOnAnotherThread(() =>
		{
			dispatcher.Post(() => runThreadId = Environment.CurrentManagedThreadId);
			return true;
		});

		Assert.AreEqual(0, runThreadId);

		PumpUntil(() => runThreadId != 0);

		Assert.AreEqual(dispatcherThreadId, runThreadId);
	}

	[TestMethod]
	public void Post_QueuedBeforeThePump_NeverRunsInline()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;

		dispatcher.Post(() => ran = true);

		Assert.IsFalse(ran);

		PumpUntil(() => ran);
	}

	[TestMethod]
	public void Post_Priorities_RunInTheOrderOfTheToolkitMapping()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		var order = new List<string>();

		dispatcher.Post(() => order.Add("context idle"), UiDispatcherPriority.ContextIdle);
		dispatcher.Post(() => order.Add("background"), UiDispatcherPriority.Background);
		dispatcher.Post(() => order.Add("render"), UiDispatcherPriority.Render);
		dispatcher.Post(() => order.Add("normal"), UiDispatcherPriority.Normal);

		// A sentinel at the lowest priority the neutral set maps runs after everything queued above it.
		bool drained = false;
		dispatcher.Post(() => drained = true, UiDispatcherPriority.ContextIdle);

		PumpUntil(() => drained, DispatcherPriority.ContextIdle);

		Assert.AreSequenceEqual(["normal", "render", "background", "context idle"], order);
	}

	[TestMethod]
	public void Schedule_RunsTheCallbackOnceOnTheDispatcherThreadAfterTheDelay()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;
		int runCount = 0;
		int runThreadId = 0;

		dispatcher.Schedule(
			TimeSpan.FromMilliseconds(1.0),

			() =>
			{
				runCount++;
				runThreadId = Environment.CurrentManagedThreadId;
			}
		);

		PumpUntil(() => runCount >= 1);
		PumpFor(TimeSpan.FromMilliseconds(30.0));

		Assert.AreEqual(1, runCount);
		Assert.AreEqual(dispatcherThreadId, runThreadId);
	}

	[TestMethod]
	public void Schedule_FromAnotherThread_RunsTheCallbackOnceOnTheDispatcherThread()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int dispatcherThreadId = Environment.CurrentManagedThreadId;
		int runCount = 0;
		int runThreadId = 0;

		RunOnAnotherThread(() =>
		{
			dispatcher.Schedule(
				TimeSpan.FromMilliseconds(1.0),

				() =>
				{
					runCount++;
					runThreadId = Environment.CurrentManagedThreadId;
				}
			);

			return true;
		});

		PumpUntil(() => runCount >= 1);
		PumpFor(TimeSpan.FromMilliseconds(30.0));

		Assert.AreEqual(1, runCount);
		Assert.AreEqual(dispatcherThreadId, runThreadId);
	}

	[TestMethod]
	public void Schedule_FromAnotherThreadAndDisposedFromThatThreadBeforeTheDelay_NeverRuns()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;

		RunOnAnotherThread(() =>
		{
			dispatcher.Schedule(TimeSpan.FromMilliseconds(1.0), () => ran = true).Dispose();
			return true;
		});

		PumpFor(TimeSpan.FromMilliseconds(50.0));

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public void Schedule_DisposedBeforeTheDelay_NeverRuns()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;
		IDisposable handle = dispatcher.Schedule(TimeSpan.FromMilliseconds(1.0), () => ran = true);

		handle.Dispose();
		handle.Dispose();

		PumpFor(TimeSpan.FromMilliseconds(50.0));

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public void Schedule_DisposedAfterItRan_IsHarmless()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		bool ran = false;
		IDisposable handle = dispatcher.Schedule(TimeSpan.FromMilliseconds(1.0), () => ran = true);

		PumpUntil(() => ran);

		handle.Dispose();
	}

	[TestMethod]
	public void Schedule_WhenTheCallbackDisposesItsOwnHandle_RunsOnce()
	{
		var dispatcher = UiDispatcher.From(ToolkitDispatcher);

		int runCount = 0;
		IDisposable? handle = null;

		handle = dispatcher.Schedule(
			TimeSpan.FromMilliseconds(1.0),

			() =>
			{
				runCount++;
				handle?.Dispose();
			}
		);

		PumpUntil(() => runCount >= 1);
		PumpFor(TimeSpan.FromMilliseconds(30.0));

		Assert.AreEqual(1, runCount);
	}

	private static void PumpUntil(Func<bool> condition) => PumpUntil(condition, DispatcherPriority.Background);

	// A wall-clock bounded pump: the toolkit dispatcher has no virtual clock, so the wait ends when the condition holds or after five seconds.
	private static void PumpUntil(Func<bool> condition, DispatcherPriority priority)
	{
		var stopwatch = Stopwatch.StartNew();

		while (!condition() && stopwatch.Elapsed < TimeSpan.FromSeconds(5.0))
			TestHost.PumpDispatcher(ToolkitDispatcher, priority);

		Assert.IsTrue(condition(), "The expected dispatcher work did not complete within the allotted time.");
	}

	// The last resort for a negative assertion: a bounded pump, after which the test checks the counter the guarded work would have changed.
	private static void PumpFor(TimeSpan duration)
	{
		var stopwatch = Stopwatch.StartNew();

		while (stopwatch.Elapsed < duration)
			TestHost.PumpDispatcher(ToolkitDispatcher, DispatcherPriority.Background);
	}

#if !AVALONIA
	// A pumping dispatcher thread that has run its shutdown to the end, so a call marshaled to it cannot run.
	private static Dispatcher StartAndShutDownDispatcherThread()
	{
		Dispatcher? dispatcher = null;
		using var started = new ManualResetEventSlim();

		var thread = new Thread(() =>
		{
			dispatcher = Dispatcher.CurrentDispatcher;
			started.Set();
			Dispatcher.Run();
		});

		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		started.Wait();

		dispatcher!.BeginInvokeShutdown(DispatcherPriority.Send);
		thread.Join();

		return dispatcher;
	}
#endif // !AVALONIA

	private static Exception? Capture(Action action)
	{
		try
		{
			action();
			return null;
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	// A dedicated thread is genuinely off the dispatcher thread, whatever the test session of the toolkit does with the thread pool: a Task.Run work
	// item can be inlined on the thread that waits for it.
	private static Task<T> StartOnAnotherThread<T>(Func<T> function)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

		var thread = new Thread(() =>
		{
			try
			{
				completion.SetResult(function());
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		});

		thread.Start();
		return completion.Task;
	}

	private static T RunOnAnotherThread<T>(Func<T> function) => StartOnAnotherThread(function).GetAwaiter().GetResult();
}
