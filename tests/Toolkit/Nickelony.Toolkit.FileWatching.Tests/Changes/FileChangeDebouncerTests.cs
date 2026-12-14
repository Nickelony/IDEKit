namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileChangeDebouncerTests
{
	[TestMethod]
	public void Queue_BurstOfChanges_DispatchesOnceAfterTheDebounceDelay()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Created);
		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);
		debouncer.Queue(TestPaths.Script("b.ext"), FileChangeKind.Created);

		// The dispatch must not run before the debounce delay elapses.
		timeProvider.Advance(TimeSpan.FromMilliseconds(49));
		Assert.AreEqual(0, dispatchCount);

		timeProvider.Advance(TimeSpan.FromMilliseconds(2));
		Assert.AreEqual(1, dispatchCount);

		Assert.IsFalse(debouncer.IsEmpty);

		FileChangeBatch batch = debouncer.DrainBatch();

		Assert.AreEqual(2, batch.Count);
		Assert.IsTrue(debouncer.IsEmpty);
	}

	[TestMethod]
	public void Queue_TimestampCrossesTheMultiplyFirstOverflowThreshold_StillDispatchesAfterTheDebounceWindow()
	{
		int dispatchCount = 0;

		// The clock starts below the point where converting the raw timestamp to milliseconds with a
		// multiply-first expression (timestamp * 1000 on a 10 MHz provider) overflows the 64-bit product, and
		// the change is pending while the clock crosses it. A wrapping conversion would compute a huge
		// remaining delay and fail while rescheduling; the divide-first conversion keeps the deadlines stable.
		var timeProvider = new FakeTimeProvider(9_223_372_036_854_700L, TimeSpan.TicksPerSecond);

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);

		timeProvider.Advance(TimeSpan.FromMilliseconds(100));

		Assert.AreEqual(1, dispatchCount);
	}

	[TestMethod]
	public void Queue_FromAZeroTimestampClock_KeepsTheMaximumLatencyAnchoredAtTheFirstChange()
	{
		int dispatchCount = 0;

		// A legitimate timestamp of 0 (a fresh fake clock) must be treated as an active burst. If it collided with
		// the "no burst" sentinel, the next change would re-anchor the burst start and widen the maximum dispatch
		// delay window beyond the first change.
		var timeProvider = new FakeTimeProvider(0, TimeSpan.TicksPerSecond);

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromMilliseconds(45),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);

		timeProvider.Advance(TimeSpan.FromMilliseconds(40));
		debouncer.Queue(TestPaths.Script("b.ext"), FileChangeKind.Changed);

		// The maximum dispatch delay (45 ms) is measured from the first change at t=0, so the dispatch must have
		// happened by t=46; an anchor reset by the second change would postpone it past the bound.
		timeProvider.Advance(TimeSpan.FromMilliseconds(6));

		Assert.AreEqual(1, dispatchCount);
	}

	[TestMethod]
	public void Queue_ContinuousChangeStream_StillDispatchesWithinTheMaximumLatency()
	{
		int dispatchCount = 0;
		long dispatchLatencyMilliseconds = -1;

		var timeProvider = new FakeTimeProvider();
		long firstQueuedMilliseconds = timeProvider.ElapsedMilliseconds;

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromMilliseconds(120),

			dispatchPendingChanges: () =>
			{
				dispatchCount++;
				dispatchLatencyMilliseconds = timeProvider.ElapsedMilliseconds - firstQueuedMilliseconds;
			},

			timeProvider
		);

		// A sustained change stream keeps postponing the debounce window, so the maximum dispatch delay is the
		// only bound that still guarantees delivery within 120 ms of the first queued change.
		for (int i = 0; i < 8; i++)
		{
			debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);
			timeProvider.Advance(TimeSpan.FromMilliseconds(20));
		}

		Assert.AreEqual(1, dispatchCount);

		Assert.IsLessThanOrEqualTo(
			120,
			dispatchLatencyMilliseconds,
			$"The dispatch latency was {dispatchLatencyMilliseconds} ms; a continuous change stream must not exceed the maximum dispatch delay."
		);
	}

	[TestMethod]
	public void Queue_WhileARetryIsPending_DoesNotShortenTheScheduledRetry()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);
		FileChangeBatch batch = debouncer.DrainBatch();

		debouncer.Requeue(batch, TimeSpan.FromMilliseconds(2000));

		// A new change must not turn the pending retry backoff into a fresh (shorter) debounce window.
		debouncer.Queue(TestPaths.Script("b.ext"), FileChangeKind.Changed);

		timeProvider.Advance(TimeSpan.FromMilliseconds(1999));
		Assert.AreEqual(0, dispatchCount);

		timeProvider.Advance(TimeSpan.FromMilliseconds(2));
		Assert.AreEqual(1, dispatchCount);

		// The scheduled retry must deliver the replayed change and the change that arrived during the backoff.
		FileChangeBatch retriedBatch = debouncer.DrainBatch();

		Assert.AreEqual(2, retriedBatch.Count);
		Assert.AreEqual(TestPaths.Script("a.ext"), retriedBatch.Changes[0].FilePath);
		Assert.AreEqual(TestPaths.Script("b.ext"), retriedBatch.Changes[1].FilePath);
	}

	[TestMethod]
	public void Requeue_DrainedBatch_DispatchesAfterTheExplicitDelay()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromHours(1),
			maxDispatchDelay: TimeSpan.FromHours(2),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);
		FileChangeBatch batch = debouncer.DrainBatch();

		Assert.AreEqual(1, batch.Count);

		debouncer.Requeue(batch, TimeSpan.FromMilliseconds(50));

		timeProvider.Advance(TimeSpan.FromMilliseconds(49));
		Assert.AreEqual(0, dispatchCount);

		timeProvider.Advance(TimeSpan.FromMilliseconds(2));
		Assert.AreEqual(1, dispatchCount);
	}

	[TestMethod]
	public void Stop_AfterQueuedChange_PreventsTheScheduledDispatch()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);
		debouncer.Stop();

		timeProvider.Advance(TimeSpan.FromSeconds(5));

		Assert.AreEqual(0, dispatchCount);
		Assert.IsFalse(debouncer.IsEmpty);
	}

	[TestMethod]
	public void Dispose_ThenQueue_IgnoresChangesAndNeverDispatches()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.Dispose();
		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Changed);

		timeProvider.Advance(TimeSpan.FromSeconds(5));

		Assert.AreEqual(0, dispatchCount);
		Assert.IsTrue(debouncer.IsEmpty);
	}

	[TestMethod]
	public async Task Queue_WithTheSystemTimeProvider_DispatchesAfterTheDebounceDelay()
	{
		int dispatchCount = 0;

		using var debouncer = new FileChangeDebouncer(
			TimeSpan.FromMilliseconds(50),
			TimeSpan.FromSeconds(30),
			() => Interlocked.Increment(ref dispatchCount)
		);

		debouncer.Queue(TestPaths.Script("a.ext"), FileChangeKind.Created);

		await TestPolling.UntilAsync(() => Volatile.Read(ref dispatchCount) == 1, TimeSpan.FromSeconds(5)).ConfigureAwait(false);
	}

	[TestMethod]
	public void QueueRename_DispatchesOnceAfterTheDebounceDelayAndDrainsOneRenamedChange()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.QueueRename(TestPaths.Script("a.ext"), TestPaths.Script("b.ext"));
		debouncer.Queue(TestPaths.Script("b.ext"), FileChangeKind.Changed);

		timeProvider.Advance(TimeSpan.FromMilliseconds(49));
		Assert.AreEqual(0, dispatchCount);

		timeProvider.Advance(TimeSpan.FromMilliseconds(2));
		Assert.AreEqual(1, dispatchCount);

		Assert.AreSequenceEqual(
			[new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext")), new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Changed)],
			[.. debouncer.DrainBatch().Changes]
		);
	}

	[TestMethod]
	public void QueueRename_OfARenameBackToTheStart_DispatchesAChangeOfTheStart()
	{
		int dispatchCount = 0;

		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => dispatchCount++,
			timeProvider
		);

		debouncer.QueueRename(TestPaths.Script("a.ext"), TestPaths.Script("b.ext"));
		debouncer.QueueRename(TestPaths.Script("b.ext"), TestPaths.Script("a.ext"));

		timeProvider.Advance(TimeSpan.FromMilliseconds(100));

		Assert.AreEqual(1, dispatchCount);
		Assert.AreEqual(new FileChange(TestPaths.Script("a.ext"), FileChangeKind.Changed), Assert.ContainsSingle(debouncer.DrainBatch().Changes));
	}

	[TestMethod]
	public void Requeue_OfABatchWithARename_KeepsTheRenameAheadOfNewerChanges()
	{
		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => { },
			timeProvider
		);

		var renamed = new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Renamed, TestPaths.Script("a.ext"));

		debouncer.Requeue(new FileChangeBatch([renamed]));
		debouncer.Queue(TestPaths.Script("c.ext"), FileChangeKind.Created);

		Assert.AreSequenceEqual([renamed, new FileChange(TestPaths.Script("c.ext"), FileChangeKind.Created)], [.. debouncer.DrainBatch().Changes]);
	}

	[TestMethod]
	public void QueueRename_WithOneEmptyPath_QueuesTheOtherPathAsTheCoalescerDoes()
	{
		var timeProvider = new FakeTimeProvider();

		using var debouncer = new FileChangeDebouncer(
			debounceDelay: TimeSpan.FromMilliseconds(50),
			maxDispatchDelay: TimeSpan.FromSeconds(30),
			dispatchPendingChanges: () => { },
			timeProvider
		);

		debouncer.QueueRename(string.Empty, TestPaths.Script("b.ext"));
		debouncer.QueueRename(TestPaths.Script("c.ext"), string.Empty);

		Assert.AreSequenceEqual(
			[new FileChange(TestPaths.Script("b.ext"), FileChangeKind.Created), new FileChange(TestPaths.Script("c.ext"), FileChangeKind.Deleted)],
			[.. debouncer.DrainBatch().Changes]
		);
	}
}
