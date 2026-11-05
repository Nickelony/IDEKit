namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the observation of a task nobody awaits: only a fault is reported, a cancellation is not, several faults arrive as one aggregate, and
/// a throwing reporter neither escapes nor faults the returned task.
/// </summary>
[TestClass]
public sealed class TaskFaultObserverTests
{
	[TestMethod]
	public async Task ObserveAsync_FaultedTask_ReportsItsOnlyException()
	{
		var failure = new InvalidOperationException("boom");
		List<Exception> reported = [];

		await TaskFaultObserver.ObserveAsync(Task.FromException(failure), reported.Add).ConfigureAwait(false);

		Assert.AreSame(failure, Assert.ContainsSingle(reported));
	}

	[TestMethod]
	public async Task ObserveAsync_TaskWithSeveralFaults_ReportsTheFlattenedAggregate()
	{
		var first = new InvalidOperationException("first");
		var second = new ArgumentException("second");
		List<Exception> reported = [];

		await TaskFaultObserver.ObserveAsync(Task.WhenAll(Task.FromException(first), Task.FromException(second)), reported.Add).ConfigureAwait(false);

		AggregateException aggregate = Assert.IsInstanceOfType<AggregateException>(Assert.ContainsSingle(reported));

		CollectionAssert.AreEquivalent(new Exception[] { first, second }, aggregate.InnerExceptions.ToArray());
	}

	[TestMethod]
	public async Task ObserveAsync_SucceededTask_ReportsNothing()
	{
		List<Exception> reported = [];

		await TaskFaultObserver.ObserveAsync(Task.CompletedTask, reported.Add).ConfigureAwait(false);

		Assert.IsEmpty(reported);
	}

	[TestMethod]
	public async Task ObserveAsync_CanceledTask_ReportsNothing()
	{
		List<Exception> reported = [];

		await TaskFaultObserver.ObserveAsync(Task.FromCanceled(new CancellationToken(canceled: true)), reported.Add).ConfigureAwait(false);

		Assert.IsEmpty(reported);
	}

	[TestMethod]
	public async Task ObserveAsync_TaskFaultedWithACancellation_ReportsNothing()
	{
		List<Exception> reported = [];

		await TaskFaultObserver.ObserveAsync(Task.FromException(new OperationCanceledException()), reported.Add).ConfigureAwait(false);

		Assert.IsEmpty(reported);
	}

	[TestMethod]
	public async Task ObserveAsync_PendingTask_ReportsWhenItFaultsAndCompletesAfterTheReport()
	{
		var source = new TaskCompletionSource();
		List<Exception> reported = [];

		Task observation = TaskFaultObserver.ObserveAsync(source.Task, reported.Add);

		Assert.IsFalse(observation.IsCompleted);
		Assert.IsEmpty(reported);

		source.SetException(new IOException("late"));

		await observation.ConfigureAwait(false);

		Assert.AreEqual("late", Assert.ContainsSingle(reported).Message);
	}

	[TestMethod]
	public async Task ObserveAsync_ThrowingReporter_IsContainedAndTheReturnedTaskDoesNotFault()
	{
		Task observation = TaskFaultObserver.ObserveAsync(Task.FromException(new InvalidOperationException("boom")), _ => throw new FormatException("reporter"));

		await observation.ConfigureAwait(false);

		Assert.IsTrue(observation.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void ObserveAsync_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => TaskFaultObserver.ObserveAsync(null!, _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => TaskFaultObserver.ObserveAsync(Task.CompletedTask, null!));
	}
}
