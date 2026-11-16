namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class RequestTimeoutCounterTests
{
	[TestMethod]
	public void RecordTimeout_CountsConsecutiveTimeoutsOfOneGeneration()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 5);

		Assert.AreEqual(1, RecordTimeout(tracker, generation: 3).ConsecutiveTimeouts);
		Assert.AreEqual(2, RecordTimeout(tracker, generation: 3).ConsecutiveTimeouts);
		Assert.AreEqual(3, tracker.TrackedGeneration);
		Assert.AreEqual(2, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void RecordTimeout_ReachingTheThreshold_MakesARestartDueOncePerGeneration()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		Assert.IsFalse(RecordTimeout(tracker, generation: 7).RestartDue);
		Assert.IsTrue(RecordTimeout(tracker, generation: 7).RestartDue);
		Assert.IsFalse(RecordTimeout(tracker, generation: 7).RestartDue, "The latch holds until the generation settles or changes.");
		Assert.AreEqual(3, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void RecordTimeout_OnANewGeneration_StartsAFreshStreakAndLatch()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		_ = RecordTimeout(tracker, generation: 7);
		Assert.IsTrue(RecordTimeout(tracker, generation: 7).RestartDue);

		Assert.IsFalse(RecordTimeout(tracker, generation: 8).RestartDue);
		Assert.AreEqual(1, tracker.ConsecutiveTimeouts);
		Assert.IsTrue(RecordTimeout(tracker, generation: 8).RestartDue);
	}

	[TestMethod]
	public void RecordTimeout_WithAZeroThreshold_NeverMakesARestartDue()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 0);

		for (int i = 0; i < 10; i++)
			Assert.IsFalse(RecordTimeout(tracker, generation: 1).RestartDue);

		Assert.AreEqual(10, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void Reset_OnTheTrackedGeneration_ClearsTheStreakAndTheRestartLatch()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		_ = RecordTimeout(tracker, generation: 4);
		Assert.IsTrue(RecordTimeout(tracker, generation: 4).RestartDue);

		tracker.Reset(4);

		Assert.AreEqual(0, tracker.ConsecutiveTimeouts);
		Assert.IsFalse(RecordTimeout(tracker, generation: 4).RestartDue);
		Assert.IsTrue(RecordTimeout(tracker, generation: 4).RestartDue, "The latch re-arms after a settlement.");
	}

	[TestMethod]
	public void Reset_FromASupersededGeneration_IsIgnored()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 3);

		_ = RecordTimeout(tracker, generation: 6);
		_ = RecordTimeout(tracker, generation: 6);

		tracker.Reset(5);

		Assert.AreEqual(6, tracker.TrackedGeneration);
		Assert.AreEqual(2, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void Reset_FromANewerGeneration_AdoptsItAndClearsTheStreak()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 3);

		_ = RecordTimeout(tracker, generation: 6);

		tracker.Reset(9);

		Assert.AreEqual(9, tracker.TrackedGeneration);
		Assert.AreEqual(0, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void RecordTimeout_OfARequestThatStartedBeforeTheLastCountedTimeout_IsNotCounted()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		(int count, bool counted, bool restartDue) = RecordTimeout(tracker, generation: 5, started: 0, timedOut: 10);
		Assert.AreEqual((1, true, false), (count, counted, restartDue));

		(count, counted, restartDue) = RecordTimeout(tracker, generation: 5, started: 0, timedOut: 10);
		Assert.AreEqual((1, false, false), (count, counted, restartDue), "A request that waited during the counted timeout adds nothing.");

		(count, counted, restartDue) = RecordTimeout(tracker, generation: 5, started: 9, timedOut: 19);
		Assert.AreEqual((1, false, false), (count, counted, restartDue), "A request that started before the counted timeout fired adds nothing.");

		Assert.AreEqual(1, tracker.ConsecutiveTimeouts);
	}

	[TestMethod]
	public void RecordTimeout_OfARequestThatStartedAfterTheLastCountedTimeout_IsCounted()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		_ = RecordTimeout(tracker, generation: 5, started: 0, timedOut: 10);

		(int count, bool counted, bool restartDue) = RecordTimeout(tracker, generation: 5, started: 10, timedOut: 20);

		Assert.AreEqual((2, true, true), (count, counted, restartDue), "A server that answers nothing still reaches the threshold.");
	}

	[TestMethod]
	public void RecordTimeout_AfterASettlement_CountsARequestThatStartedBeforeTheEarlierTimeout()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		_ = RecordTimeout(tracker, generation: 5, started: 0, timedOut: 10);
		tracker.Reset(5);

		Assert.IsTrue(RecordTimeout(tracker, generation: 5, started: 4, timedOut: 14).Counted);
	}

	[TestMethod]
	public void RecordTimeout_OnANewGeneration_CountsARequestThatStartedBeforeTheEarlierGenerationTimeout()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 2);

		_ = RecordTimeout(tracker, generation: 5, started: 0, timedOut: 10);

		Assert.IsTrue(RecordTimeout(tracker, generation: 6, started: 4, timedOut: 14).Counted);
	}

	[TestMethod]
	public void RecordTimeout_FromAGenerationOlderThanTheTrackedOne_IsNotCountedAndLeavesTheStreakAlone()
	{
		var tracker = new RequestTimeoutCounter(restartThreshold: 3);

		_ = RecordTimeout(tracker, generation: 6);
		_ = RecordTimeout(tracker, generation: 6, started: 20, timedOut: 30);

		(int count, bool counted, bool restartDue) = RecordTimeout(tracker, generation: 5, started: 40, timedOut: 50);

		Assert.AreEqual((2, false, false), (count, counted, restartDue), "A late timeout of a replaced connection adds nothing.");
		Assert.AreEqual(6, tracker.TrackedGeneration);
		Assert.AreEqual(2, tracker.ConsecutiveTimeouts);

		Assert.AreEqual(
			(3, true, true),
			RecordTimeout(tracker, generation: 6, started: 30, timedOut: 60),
			"The streak of the tracked generation goes on."
		);
	}

	private static (int ConsecutiveTimeouts, bool Counted, bool RestartDue) RecordTimeout(
		RequestTimeoutCounter tracker,
		long generation,
		long started = 0,
		long timedOut = 0
	)
	{
		return tracker.RecordTimeout(generation, startedTimestamp: started, timedOutTimestamp: timedOut);
	}
}
