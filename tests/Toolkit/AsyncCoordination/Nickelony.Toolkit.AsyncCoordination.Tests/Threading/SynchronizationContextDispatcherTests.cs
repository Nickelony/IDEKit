using System.Collections.Concurrent;

namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the dispatcher contract over a synchronization context: the creating thread owns the dispatcher and its current
/// context is the one route back, and a callback scheduled for later reaches the owner thread through that context
/// unless its handle was disposed first. A callback posted at once reaches the owner thread the same way,
/// unless the context rejects the post. A call runs inline on the owner thread and marshals through the context
/// from another thread, whether or not the context runs a sent call inline.
/// </summary>
[TestClass]
public sealed class SynchronizationContextDispatcherTests
{
	private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(50.0);

	[TestMethod]
	public void Constructor_WithoutASynchronizationContext_Throws()
	{
		using var scope = new ContextScope(null);
		Assert.ThrowsExactly<InvalidOperationException>(() => new SynchronizationContextDispatcher(TimeProvider.System));
	}

	[TestMethod]
	public void Constructor_OnlyTheBaseSynchronizationContext_Throws()
	{
		using var scope = new ContextScope(new SynchronizationContext());
		Assert.ThrowsExactly<InvalidOperationException>(() => new SynchronizationContextDispatcher(TimeProvider.System));
	}

	[TestMethod]
	public void CheckAccess_OnTheCreatingThread_IsTrueAndOnAnotherThreadFalse()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		bool onAnotherThread = true;

		RunOnDedicatedThread(() => onAnotherThread = dispatcher.CheckAccess());

		Assert.IsTrue(dispatcher.CheckAccess());
		Assert.IsFalse(onAnotherThread);
	}

	[TestMethod]
	public void VerifyAccess_OnAnotherThread_ThrowsInvalidOperationException()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Exception? failure = null;

		dispatcher.VerifyAccess();

		RunOnDedicatedThread(() =>
		{
			try
			{
				dispatcher.VerifyAccess();
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
	}

	[TestMethod]
	public void Schedule_AfterTheDelay_PostsThroughTheContextAndRunsTheCallbackWhenTheContextRunsIt()
	{
		var context = new RecordingSynchronizationContext();

		using var scope = new ContextScope(context);

		var time = new FakeTimeProvider();
		var dispatcher = new SynchronizationContextDispatcher(time);

		int ran = 0;

		using IDisposable handle = dispatcher.Schedule(s_delay, () => ran++);

		time.Advance(s_delay - TimeSpan.FromMilliseconds(1.0));

		Assert.AreEqual(0, context.PostedCount);

		time.Advance(TimeSpan.FromMilliseconds(1.0));

		Assert.AreEqual(1, context.PostedCount);
		Assert.AreEqual(0, ran);

		context.RunPosted();

		Assert.AreEqual(1, ran);
	}

	[TestMethod]
	public void Schedule_AfterTheContextOfTheThreadChanged_StillPostsThroughTheContextOfTheCreation()
	{
		var created = new RecordingSynchronizationContext();
		var replacement = new RecordingSynchronizationContext();
		var time = new FakeTimeProvider();

		using var scope = new ContextScope(created);
		var dispatcher = new SynchronizationContextDispatcher(time);

		SynchronizationContext.SetSynchronizationContext(replacement);

		using IDisposable handle = dispatcher.Schedule(s_delay, static () => { });

		time.Advance(s_delay);

		Assert.AreEqual(1, created.PostedCount);
		Assert.AreEqual(0, replacement.PostedCount);
	}

	[TestMethod]
	public void Schedule_DisposedBeforeTheTimerFires_PostsNothing()
	{
		var context = new RecordingSynchronizationContext();

		using var scope = new ContextScope(context);

		var time = new FakeTimeProvider();
		var dispatcher = new SynchronizationContextDispatcher(time);

		int ran = 0;

		dispatcher.Schedule(s_delay, () => ran++).Dispose();
		time.Advance(s_delay);
		context.RunPosted();

		Assert.AreEqual(0, context.PostedCount);
		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void Schedule_DisposedAfterTheTimerFiredAndBeforeThePostRan_RunsNothing()
	{
		var context = new RecordingSynchronizationContext();

		using var scope = new ContextScope(context);

		var time = new FakeTimeProvider();
		var dispatcher = new SynchronizationContextDispatcher(time);

		int ran = 0;

		IDisposable handle = dispatcher.Schedule(s_delay, () => ran++);

		time.Advance(s_delay);

		Assert.AreEqual(1, context.PostedCount);

		handle.Dispose();
		context.RunPosted();

		// The tick is already queued on the owner thread when the handle is disposed, and it still runs nothing.
		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void Schedule_TheContextRejectsThePost_KeepsTheFaultOffTheTimerThread()
	{
		var context = new RecordingSynchronizationContext { PostFault = new InvalidOperationException("The dispatcher shut down.") };

		using var scope = new ContextScope(context);

		var time = new FakeTimeProvider();
		var dispatcher = new SynchronizationContextDispatcher(time);

		int ran = 0;

		using IDisposable handle = dispatcher.Schedule(s_delay, () => ran++);

		time.Advance(s_delay);

		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void Post_OnAnotherThread_PostsThroughTheContextAndRunsTheCallbackWhenTheContextRunsIt()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;

		RunOnDedicatedThread(() => dispatcher.Post(() => ran++));

		Assert.AreEqual(1, context.PostedCount);
		Assert.AreEqual(0, ran);

		context.RunPosted();

		Assert.AreEqual(1, ran);
	}

	[TestMethod]
	public void Constructor_WithoutATimeProvider_UsesTheSystemClock()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher();

		using IDisposable handle = dispatcher.Schedule(TimeSpan.Zero, static () => { });

		Assert.IsTrue(SpinWait.SpinUntil(() => context.PostedCount == 1, TimeSpan.FromSeconds(5.0)));
	}

	[TestMethod]
	public void Schedule_OnAnotherThread_RunsTheCallbackOnTheOwnerThread()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(owner.TimeProvider);

		int ranOn = -1;

		RunOnDedicatedThread(() => dispatcher.Schedule(s_delay, () => ranOn = Environment.CurrentManagedThreadId));

		owner.Advance(s_delay);

		Assert.AreEqual(owner.OwnerThreadId, ranOn);
	}

	[TestMethod]
	public void Invoke_OnTheOwnerThread_RunsTheCallbackInlineWithoutTheContext()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;

		dispatcher.Invoke(() => ran++);

		Assert.AreEqual(1, ran);
		Assert.AreEqual(0, context.SentCount);
		Assert.AreEqual(0, context.PostedCount);
	}

	[TestMethod]
	public void Invoke_OnTheOwnerThread_LetsAFailureOfTheCallbackPropagate()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Assert.ThrowsExactly<FormatException>(() => dispatcher.Invoke(static () => throw new FormatException()));
	}

	[TestMethod]
	public void Invoke_OnAnotherThread_RunsTheCallbackOnTheOwnerThreadAndReturnsAfterItRan()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ranOn = -1;
		bool hadRunWhenTheCallReturned = false;

		var call = Task.Run(() =>
		{
			dispatcher.Invoke(() => ranOn = Environment.CurrentManagedThreadId);
			hadRunWhenTheCallReturned = ranOn != -1;
		});

		owner.PumpUntil(() => call.IsCompleted);
		call.GetAwaiter().GetResult();

		Assert.AreEqual(owner.OwnerThreadId, ranOn);
		Assert.IsTrue(hadRunWhenTheCallReturned);
	}

	[TestMethod]
	public void Invoke_OnAnotherThread_PostsThroughTheContextAndWaitsForTheOwnerToRunIt()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;

		Task call = Task.Run(() => dispatcher.Invoke(() => ran++));

		Assert.IsTrue(SpinWait.SpinUntil(() => context.PostedCount == 1, TimeSpan.FromSeconds(5.0)));
		Assert.IsFalse(call.IsCompleted);
		Assert.AreEqual(0, ran);

		context.RunPosted();
		call.GetAwaiter().GetResult();

		Assert.AreEqual(1, ran);
		Assert.AreEqual(0, context.SentCount);
	}

	[TestMethod]
	public void Invoke_OnAnotherThreadWithAContextThatRunsASentCallInline_StillRunsTheCallbackOnTheOwnerThread()
	{
		var context = new TestPostOnlySynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ranOn = -1;

		Task call = Task.Run(() => dispatcher.Invoke(() => ranOn = Environment.CurrentManagedThreadId));

		Assert.IsTrue(SpinWait.SpinUntil(() => context.RunPosted() || call.IsCompleted, TimeSpan.FromSeconds(5.0)));
		call.GetAwaiter().GetResult();

		Assert.AreEqual(Environment.CurrentManagedThreadId, ranOn);
	}

	[TestMethod]
	public void Invoke_OnAnotherThread_TheContextRejectsThePost_ThrowsOperationCanceledException()
	{
		var context = new RecordingSynchronizationContext { PostFault = new InvalidOperationException("The dispatcher shut down.") };
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;
		Exception? failure = null;

		RunOnDedicatedThread(() =>
		{
			try
			{
				dispatcher.Invoke(() => ran++);
			}
			catch (Exception exception)
			{
				failure = exception;
			}
		});

		Assert.IsInstanceOfType<OperationCanceledException>(failure);
		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public async Task Invoke_OnAnotherThread_RethrowsAFailureOfTheCallbackOnTheCaller()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		var call = Task.Run(() => dispatcher.Invoke(static () => throw new FormatException()));

		owner.PumpUntil(() => call.IsCompleted);

		await Assert.ThrowsExactlyAsync<FormatException>(() => call);
	}

	[TestMethod]
	public void InvokeOfAResult_OnTheOwnerThread_ReturnsTheResultInlineWithoutTheContext()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int result = dispatcher.Invoke(static () => 42);

		Assert.AreEqual(42, result);
		Assert.AreEqual(0, context.SentCount);
	}

	[TestMethod]
	public void InvokeOfAResult_OnAnotherThread_ReturnsTheResultOfTheCallbackThatRanOnTheOwnerThread()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Task<int> call = Task.Run(() => dispatcher.Invoke(static () => Environment.CurrentManagedThreadId));

		owner.PumpUntil(() => call.IsCompleted);

		Assert.AreEqual(owner.OwnerThreadId, call.GetAwaiter().GetResult());
	}

	[TestMethod]
	public async Task InvokeOfAResult_OnAnotherThread_RethrowsAFailureOfTheCallbackOnTheCaller()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Task<int> call = Task.Run(() => dispatcher.Invoke<int>(static () => throw new FormatException()));

		owner.PumpUntil(() => call.IsCompleted);

		await Assert.ThrowsExactlyAsync<FormatException>(() => call);
	}

	[TestMethod]
	public void InvokeAsync_OnTheOwnerThread_RunsTheCallbackInlineAndReturnsACompletedTask()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;

		Task task = dispatcher.InvokeAsync(() => ran++);

		Assert.AreEqual(1, ran);
		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.AreEqual(0, context.PostedCount);
	}

	[TestMethod]
	public void InvokeAsync_WithATokenCanceledBeforeTheCall_ReturnsACanceledTaskOnEveryPathAndPostsNothing()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);
		using var canceled = new CancellationTokenSource();

		canceled.Cancel();

		int ran = 0;
		Task onTheOwnerThread = dispatcher.InvokeAsync(() => ran++, canceled.Token);
		Task onAnotherThread = Task.CompletedTask;

		RunOnDedicatedThread(() => onAnotherThread = dispatcher.InvokeAsync(() => ran++, canceled.Token));

		Assert.IsTrue(onTheOwnerThread.IsCanceled);
		Assert.IsTrue(onAnotherThread.IsCanceled);
		Assert.AreEqual(0, ran);
		Assert.AreEqual(0, context.PostedCount);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_WithATokenCanceledWhileQueued_CancelsTheTaskAtOnceAndSkipsTheCallback()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);
		using var cancellation = new CancellationTokenSource();

		int ran = 0;
		Task task = Task.CompletedTask;

		RunOnDedicatedThread(() => task = dispatcher.InvokeAsync(() => ran++, cancellation.Token));

		Assert.IsFalse(task.IsCompleted);

		cancellation.Cancel();

		Assert.IsTrue(task.IsCanceled, "The call ends before the owner thread pumps, so a caller does not wait for a busy thread.");

		owner.PumpUntilIdle();

		Assert.AreEqual(0, ran, "The owner thread skipped the callback when it reached it.");
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_WithATokenThatIsNotCanceled_RunsTheCallbackAndCompletes()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);
		using var cancellation = new CancellationTokenSource();

		int ran = 0;
		Task task = Task.CompletedTask;

		RunOnDedicatedThread(() => task = dispatcher.InvokeAsync(() => ran++, cancellation.Token));

		owner.PumpUntilIdle();
		cancellation.Cancel();

		Assert.IsTrue(task.IsCompletedSuccessfully, "A token canceled after the callback ran changes nothing.");
		Assert.AreEqual(1, ran);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_WithATokenCanceledWhileTheCallbackRuns_TheTaskTakesTheFaultOfTheCallback()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);
		using var cancellation = new CancellationTokenSource();

		Task task = Task.CompletedTask;

		RunOnDedicatedThread(
			() => task = dispatcher.InvokeAsync(
				() =>
				{
					// The callback runs, so the token can no longer cancel the call.
					cancellation.Cancel();
					throw new FormatException();
				},

				cancellation.Token
			)
		);

		owner.PumpUntilIdle();

		Assert.IsTrue(task.IsFaulted, "A callback that started ends the call with its own outcome.");
		Assert.IsInstanceOfType<FormatException>(task.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_WithATokenCanceledWhileTheCallbackRuns_TheTaskCompletesWhenTheCallbackReturns()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);
		using var cancellation = new CancellationTokenSource();

		int ran = 0;
		Task task = Task.CompletedTask;

		RunOnDedicatedThread(
			() => task = dispatcher.InvokeAsync(
				() =>
				{
					cancellation.Cancel();
					ran++;
				},

				cancellation.Token
			)
		);

		owner.PumpUntilIdle();

		Assert.AreEqual(1, ran);
		Assert.IsTrue(task.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void InvokeAsync_OnTheOwnerThread_FaultsTheTaskWhenTheCallbackThrows()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Task task = dispatcher.InvokeAsync(static () => throw new FormatException());

		Assert.IsTrue(task.IsFaulted);
		Assert.IsInstanceOfType<FormatException>(task.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_ReturnsAtOnceAndCompletesWhenTheOwnerThreadRanTheCallback()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ranOn = -1;

		Task task = Task.CompletedTask;

		RunOnDedicatedThread(() => task = dispatcher.InvokeAsync(() => ranOn = Environment.CurrentManagedThreadId));

		Assert.IsFalse(task.IsCompleted);
		Assert.AreEqual(-1, ranOn);

		owner.PumpUntilIdle();

		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.AreEqual(owner.OwnerThreadId, ranOn);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_FaultsTheTaskWhenTheCallbackThrows()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Task task = Task.CompletedTask;

		RunOnDedicatedThread(() => task = dispatcher.InvokeAsync(static () => throw new FormatException()));

		owner.PumpUntilIdle();

		Assert.IsTrue(task.IsFaulted);
		Assert.IsInstanceOfType<FormatException>(task.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsync_TheContextRejectsThePost_CancelsTheTaskAndRunsNothing()
	{
		var context = new RecordingSynchronizationContext { PostFault = new InvalidOperationException("The dispatcher shut down.") };
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;
		Task task = Task.CompletedTask;

		RunOnDedicatedThread(() => task = dispatcher.InvokeAsync(() => ran++));

		Assert.IsTrue(task.IsCanceled);
		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void Post_QueuesTheCallbackOnTheContextAtEveryPriorityAndRunsItWhenTheContextRunsIt()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;
		UiDispatcherPriority[] priorities = Enum.GetValues<UiDispatcherPriority>();

		dispatcher.Post(() => ran++);

		foreach (UiDispatcherPriority priority in priorities)
			dispatcher.Post(() => ran++, priority);

		Assert.AreEqual(1 + priorities.Length, context.PostedCount);
		Assert.AreEqual(0, ran);

		context.RunPosted();

		Assert.AreEqual(1 + priorities.Length, ran);
	}

	[TestMethod]
	public void Post_TheContextRejectsThePost_ReturnsAndRunsNothing()
	{
		var context = new RecordingSynchronizationContext { PostFault = new InvalidOperationException("The dispatcher shut down.") };
		using var scope = new ContextScope(context);
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		int ran = 0;

		dispatcher.Post(() => ran++);

		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void AMemberWithANullCallback_ThrowsArgumentNullException()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		Action[] calls =
		[
			() => dispatcher.Invoke(null!),
			() => dispatcher.Invoke<int>(null!),
			() => dispatcher.InvokeAsync(null!),
			() => dispatcher.Post(null!),
			() => dispatcher.Schedule(s_delay, null!),
		];

		foreach (Action call in calls)
			Assert.AreEqual("callback", Assert.ThrowsExactly<ArgumentNullException>(call).ParamName);
	}

	[TestMethod]
	public void Schedule_WithANegativeDelay_ThrowsArgumentOutOfRangeException()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new SynchronizationContextDispatcher(TimeProvider.System);

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			dispatcher.Schedule(TimeSpan.FromMilliseconds(-1.0), static () => { })
		);

		Assert.AreEqual("delay", exception.ParamName);
	}

	private static void RunOnDedicatedThread(Action action)
	{
		var thread = new Thread(() => action());

		thread.Start();
		thread.Join();
	}

	// A pump context that overrides only Post, so the base Send runs a sent call inline on the sending thread.
	private sealed class TestPostOnlySynchronizationContext : SynchronizationContext
	{
		private readonly ConcurrentQueue<Action> _posted = new();

		public override void Post(SendOrPostCallback d, object? state) => _posted.Enqueue(() => d(state));

		/// <summary>Runs one queued post on the calling thread and reports whether there was one.</summary>
		public bool RunPosted()
		{
			if (!_posted.TryDequeue(out Action? post))
				return false;

			post();
			return true;
		}
	}

	// Makes a context the current one of the test thread and puts the previous one back, because the test host reuses its threads.
	private sealed class ContextScope : IDisposable
	{
		private readonly SynchronizationContext? _previous = SynchronizationContext.Current;

		public ContextScope(SynchronizationContext? context) => SynchronizationContext.SetSynchronizationContext(context);

		public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previous);
	}
}
