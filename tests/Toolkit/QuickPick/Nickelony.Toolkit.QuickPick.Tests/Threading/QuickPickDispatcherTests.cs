using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>
/// Pins what the controller relies on from its dispatcher: the creating thread owns it and its current context is the one route back, and a callback
/// scheduled for later reaches the owner thread through that context unless its handle was disposed first. A callback posted at once reaches
/// the owner thread the same way, unless the context rejects the post. It also pins the members of the dispatcher contract that the dispatcher
/// implements: a call runs inline on the owner thread and marshals through the context from another thread.
/// </summary>
[TestClass]
public sealed class QuickPickDispatcherTests
{
	private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(50.0);

	[TestMethod]
	public void Constructor_WithoutASynchronizationContext_Throws()
	{
		using var scope = new ContextScope(null);
		Assert.ThrowsExactly<InvalidOperationException>(() => new QuickPickDispatcher(TimeProvider.System));
	}

	[TestMethod]
	public void Constructor_OnlyTheBaseSynchronizationContext_Throws()
	{
		using var scope = new ContextScope(new SynchronizationContext());
		Assert.ThrowsExactly<InvalidOperationException>(() => new QuickPickDispatcher(TimeProvider.System));
	}

	[TestMethod]
	public void CheckAccess_OnTheCreatingThread_IsTrueAndOnAnotherThreadFalse()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		bool onAnotherThread = true;

		RunOnDedicatedThread(() => onAnotherThread = dispatcher.CheckAccess());

		Assert.IsTrue(dispatcher.CheckAccess());
		Assert.IsFalse(onAnotherThread);
	}

	[TestMethod]
	public void VerifyAccess_OnAnotherThread_ThrowsInvalidOperationException()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(time);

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
		var dispatcher = new QuickPickDispatcher(time);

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
		var dispatcher = new QuickPickDispatcher(time);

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
		var dispatcher = new QuickPickDispatcher(time);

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
		var dispatcher = new QuickPickDispatcher(time);

		int ran = 0;

		using IDisposable handle = dispatcher.Schedule(s_delay, () => ran++);

		time.Advance(s_delay);

		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void TryPost_OnAnotherThread_PostsThroughTheContextAndRunsTheCallbackWhenTheContextRunsIt()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ran = 0;
		bool posted = false;

		RunOnDedicatedThread(() => posted = dispatcher.TryPost(() => ran++));

		Assert.IsTrue(posted);
		Assert.AreEqual(1, context.PostedCount);
		Assert.AreEqual(0, ran);

		context.RunPosted();

		Assert.AreEqual(1, ran);
	}

	[TestMethod]
	public void TryPost_TheContextRejectsThePost_ReportsFalseAndRunsNothing()
	{
		var context = new RecordingSynchronizationContext { PostFault = new InvalidOperationException("The dispatcher shut down.") };
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ran = 0;

		Assert.IsFalse(dispatcher.TryPost(() => ran++));
		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void TheDispatcher_IsAUiDispatcher()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());

		Assert.IsInstanceOfType<IUiDispatcher>(new QuickPickDispatcher(TimeProvider.System));
	}

	[TestMethod]
	public void Invoke_OnTheOwnerThread_RunsTheCallbackInlineWithoutTheContext()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		Assert.ThrowsExactly<FormatException>(() => dispatcher.Invoke(static () => throw new FormatException()));
	}

	[TestMethod]
	public void Invoke_OnAnotherThread_RunsTheCallbackOnTheOwnerThreadAndReturnsAfterItRan()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ranOn = -1;
		bool hadRunWhenTheCallReturned = false;

		Task call = Task.Run(() =>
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
	public void Invoke_OnAnotherThread_SendsThroughTheContext()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ran = 0;

		RunOnDedicatedThread(() => dispatcher.Invoke(() => ran++));

		Assert.AreEqual(1, ran);
		Assert.AreEqual(1, context.SentCount);
		Assert.AreEqual(0, context.PostedCount);
	}

	[TestMethod]
	public void Invoke_OnAnotherThread_RethrowsAFailureOfTheCallbackOnTheCaller()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		Task call = Task.Run(() => dispatcher.Invoke(static () => throw new FormatException()));

		owner.PumpUntil(() => call.IsCompleted);

		Assert.ThrowsExactly<FormatException>(() => call.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void InvokeOfAResult_OnTheOwnerThread_ReturnsTheResultInlineWithoutTheContext()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int result = dispatcher.Invoke(static () => 42);

		Assert.AreEqual(42, result);
		Assert.AreEqual(0, context.SentCount);
	}

	[TestMethod]
	public void InvokeOfAResult_OnAnotherThread_ReturnsTheResultOfTheCallbackThatRanOnTheOwnerThread()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		Task<int> call = Task.Run(() => dispatcher.Invoke(static () => Environment.CurrentManagedThreadId));

		owner.PumpUntil(() => call.IsCompleted);

		Assert.AreEqual(owner.OwnerThreadId, call.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void InvokeOfAResult_OnAnotherThread_RethrowsAFailureOfTheCallbackOnTheCaller()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		Task<int> call = Task.Run(() => dispatcher.Invoke<int>(static () => throw new FormatException()));

		owner.PumpUntil(() => call.IsCompleted);

		Assert.ThrowsExactly<FormatException>(() => call.GetAwaiter().GetResult());
	}

	[TestMethod]
	public void InvokeAsync_OnTheOwnerThread_RunsTheCallbackInlineAndReturnsACompletedTask()
	{
		var context = new RecordingSynchronizationContext();
		using var scope = new ContextScope(context);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ran = 0;

		Task task = dispatcher.InvokeAsync(() => ran++);

		Assert.AreEqual(1, ran);
		Assert.IsTrue(task.IsCompletedSuccessfully);
		Assert.AreEqual(0, context.PostedCount);
	}

	[TestMethod]
	public void InvokeAsync_OnTheOwnerThread_FaultsTheTaskWhenTheCallbackThrows()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		Task task = dispatcher.InvokeAsync(static () => throw new FormatException());

		Assert.IsTrue(task.IsFaulted);
		Assert.IsInstanceOfType<FormatException>(task.Exception!.InnerException);
	}

	[TestMethod]
	public void InvokeAsync_OnAnotherThread_ReturnsAtOnceAndCompletesWhenTheOwnerThreadRanTheCallback()
	{
		using var owner = new FakePumpedUiThread(installSynchronizationContext: true);
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

		int ran = 0;

		dispatcher.Post(() => ran++);

		Assert.AreEqual(0, ran);
	}

	[TestMethod]
	public void AMemberWithANullCallback_ThrowsArgumentNullException()
	{
		using var scope = new ContextScope(new RecordingSynchronizationContext());
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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
		var dispatcher = new QuickPickDispatcher(TimeProvider.System);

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

	// Makes a context the current one of the test thread and puts the previous one back, because the test host reuses its threads.
	private sealed class ContextScope : IDisposable
	{
		private readonly SynchronizationContext? _previous = SynchronizationContext.Current;

		public ContextScope(SynchronizationContext? context) => SynchronizationContext.SetSynchronizationContext(context);

		public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previous);
	}
}
