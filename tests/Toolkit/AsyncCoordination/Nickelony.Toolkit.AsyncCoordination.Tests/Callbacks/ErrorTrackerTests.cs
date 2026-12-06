namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Covers the error list: repeats count as one entry, the bound, the report event and the observation of a task.
/// </summary>
[TestClass]
public sealed class ErrorTrackerTests
{
	public required TestContext TestContext { get; set; }

	// The exception thrown from one line has one text, so two calls make the same error and not the same instance.
	private static InvalidOperationException ThrowFromTheSameLine(string message = "boom")
	{
		try
		{
			throw new InvalidOperationException(message);
		}
		catch (InvalidOperationException exception)
		{
			return exception;
		}
	}

	private static ArgumentException ThrowFromAnotherLine()
	{
		try
		{
			throw new ArgumentException("other");
		}
		catch (ArgumentException exception)
		{
			return exception;
		}
	}

	[TestMethod]
	public void Report_OfAnError_ListsItOnceWithItsTypeMessageAndDetails()
	{
		var tracker = new ErrorTracker();

		tracker.Report(ThrowFromTheSameLine("disk full"));

		ErrorEntry entry = tracker.Entries.Single();

		Assert.AreEqual(1, entry.Count);
		Assert.AreEqual(nameof(InvalidOperationException), entry.ExceptionType);
		Assert.AreEqual("disk full", entry.Message);

		Assert.Contains(nameof(ThrowFromTheSameLine), entry.Details);
		Assert.AreEqual(entry.FirstReportedAt, entry.LastReportedAt);
	}

	[TestMethod]
	public void Report_OfTheSameErrorAgain_CountsItAsOneEntry()
	{
		var tracker = new ErrorTracker();

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromTheSameLine());

		Assert.AreEqual(3, tracker.Entries.Single().Count);
	}

	[TestMethod]
	public void Report_OfDifferentErrors_ListsThemInTheOrderTheyCame()
	{
		var tracker = new ErrorTracker();

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromAnotherLine());
		tracker.Report(ThrowFromTheSameLine());

		Assert.AreSequenceEqual(
			[nameof(InvalidOperationException), nameof(ArgumentException)],
			[.. tracker.Entries.Select(entry => entry.ExceptionType)]
		);

		Assert.AreSequenceEqual([2, 1], [.. tracker.Entries.Select(entry => entry.Count)]);
	}

	[TestMethod]
	public void Report_OfTheSameExceptionInstanceTwice_CountsItOnce()
	{
		var tracker = new ErrorTracker();
		InvalidOperationException exception = ThrowFromTheSameLine();

		tracker.Report(exception);
		tracker.Report(exception);

		Assert.AreEqual(1, tracker.Entries.Single().Count);
	}

	[TestMethod]
	public void Report_PastTheBoundOfTheList_CountsTheErrorWithoutListingIt()
	{
		var tracker = new ErrorTracker(maxEntries: 1);
		List<ErrorReportedEventArgs> raised = [];

		tracker.ErrorReported += (_, e) => raised.Add(e);

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromAnotherLine());

		Assert.HasCount(1, tracker.Entries);
		Assert.AreEqual(1, tracker.UnlistedCount);
		Assert.IsFalse(raised[1].IsListed);
		Assert.IsTrue(raised[0].IsListed);
	}

	[TestMethod]
	public void Report_RaisesTheEventForAFirstReportAndForEachRepeat()
	{
		var tracker = new ErrorTracker();
		List<int> counts = [];

		tracker.ErrorReported += (_, e) => counts.Add(e.Entry.Count);

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromTheSameLine());

		Assert.AreSequenceEqual([1, 2], counts);
	}

	[TestMethod]
	public void Report_AHandlerThatThrows_DoesNotReachTheReporterAndTheLaterHandlersStillRun()
	{
		var tracker = new ErrorTracker();
		int later = 0;

		tracker.ErrorReported += (_, _) => throw new InvalidOperationException("The handler failed.");
		tracker.ErrorReported += (_, _) => later++;

		tracker.Report(ThrowFromTheSameLine());

		Assert.AreEqual(1, later);
		Assert.AreEqual(1, tracker.Entries.Single().Count, "The failed handler adds no entry of its own, because its fault has no receiver.");
		Assert.AreEqual(0, tracker.UnlistedCount);
	}

	[TestMethod]
	public void Report_WithADispatcherAndAHandlerThatThrows_ContainsItOnTheDispatcher()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new ErrorTracker(dispatcher: dispatcher);
		int later = 0;

		tracker.ErrorReported += (_, _) => throw new InvalidOperationException("The handler failed.");
		tracker.ErrorReported += (_, _) => later++;

		tracker.Report(ThrowFromTheSameLine());

		Assert.AreEqual(1, dispatcher.PostCount);
		Assert.AreEqual(1, later);
	}

	[TestMethod]
	public void Report_RepeatsOfAnErrorPastTheBound_KeepTheCountOfTheEventAtOne()
	{
		var tracker = new ErrorTracker(maxEntries: 1);
		List<ErrorReportedEventArgs> raised = [];

		tracker.ErrorReported += (_, e) => raised.Add(e);

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromAnotherLine());
		tracker.Report(ThrowFromAnotherLine());

		Assert.IsFalse(raised[1].IsListed);
		Assert.IsFalse(raised[2].IsListed);
		Assert.AreEqual(1, raised[2].Entry.Count, "The repeats of an unlisted error count in UnlistedCount only.");
		Assert.AreEqual(2, tracker.UnlistedCount);
	}

	[TestMethod]
	public void Report_WithADispatcher_PostsTheEvent()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new ErrorTracker(dispatcher: dispatcher);

		int raised = 0;

		tracker.ErrorReported += (_, _) => raised++;
		tracker.Report(ThrowFromTheSameLine());

		Assert.AreEqual(1, dispatcher.PostCount);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void Report_StampsTheFirstAndTheLastReportWithTheClock()
	{
		var clock = new FakeTimeProvider
		{
			UtcNow = new DateTimeOffset(year: 2026, month: 11, day: 13, hour: 10, minute: 0, second: 0, offset: TimeSpan.Zero),
		};

		var tracker = new ErrorTracker(maxEntries: 10, dispatcher: null, timeProvider: clock);

		tracker.Report(ThrowFromTheSameLine());
		clock.UtcNow = clock.UtcNow.AddMinutes(5);
		tracker.Report(ThrowFromTheSameLine());

		ErrorEntry entry = tracker.Entries.Single();

		Assert.AreEqual(
			new DateTimeOffset(year: 2026, month: 11, day: 13, hour: 10, minute: 0, second: 0, offset: TimeSpan.Zero),
			entry.FirstReportedAt
		);

		Assert.AreEqual(
			new DateTimeOffset(year: 2026, month: 11, day: 13, hour: 10, minute: 5, second: 0, offset: TimeSpan.Zero),
			entry.LastReportedAt
		);
	}

	[TestMethod]
	public void Clear_ForgetsTheListedErrorsAndTheUnlistedCount()
	{
		var tracker = new ErrorTracker(maxEntries: 1);

		tracker.Report(ThrowFromTheSameLine());
		tracker.Report(ThrowFromAnotherLine());

		tracker.Clear();

		Assert.IsEmpty(tracker.Entries);
		Assert.AreEqual(0, tracker.UnlistedCount);

		tracker.Report(ThrowFromTheSameLine());

		Assert.AreEqual(1, tracker.Entries.Single().Count, "A cleared error starts counting again.");
	}

	[TestMethod]
	public void Clear_ForgetsTheReportedExceptions_SoTheSameInstanceIsListedAgain()
	{
		var tracker = new ErrorTracker();
		InvalidOperationException exception = ThrowFromTheSameLine();

		tracker.Report(exception);
		tracker.Report(exception);

		Assert.AreEqual(1, tracker.Entries.Single().Count, "The same instance counts once.");

		tracker.Clear();
		tracker.Report(exception);

		Assert.AreEqual(1, tracker.Entries.Single().Count);
		Assert.AreEqual(exception.Message, tracker.Entries.Single().Message);
	}

	[TestMethod]
	public async Task ObserveAsync_OfAFaultedTask_ReportsItsFault()
	{
		var tracker = new ErrorTracker();

		await tracker.ObserveAsync(Task.FromException(ThrowFromTheSameLine("in a task")));

		Assert.AreEqual("in a task", tracker.Entries.Single().Message);
	}

	[TestMethod]
	public async Task ObserveAsync_OfASucceededOrCanceledTask_ReportsNothing()
	{
		var tracker = new ErrorTracker();

		await tracker.ObserveAsync(Task.CompletedTask);
		await tracker.ObserveAsync(Task.FromCanceled(new CancellationToken(canceled: true)));

		Assert.IsEmpty(tracker.Entries);
	}

	[TestMethod]
	public async Task Report_FromManyThreadsAtOnce_CountsEveryReport()
	{
		var tracker = new ErrorTracker();

		await Task.WhenAll(
			Enumerable.Range(0, 100).Select(_ => Task.Run(() => tracker.Report(ThrowFromTheSameLine()), TestContext.CancellationToken))
		);

		Assert.AreEqual(100, tracker.Entries.Single().Count);
	}

	[TestMethod]
	public void Constructor_WithABoundThatIsNotPositive_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ErrorTracker(maxEntries: 0));

	[TestMethod]
	public void Report_OfNoException_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new ErrorTracker().Report(null!));

	[TestMethod]
	public void DefaultMaxEntries_IsOneHundred() => Assert.AreEqual(100, ErrorTracker.DefaultMaxEntries);
}
