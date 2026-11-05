namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>
/// Pins the observation of a task nobody awaits: only a fault is reported, a cancellation is not, several faults arrive as one aggregate,
/// and a throwing reporter neither escapes nor faults the returned task.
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

		Assert.AreSequenceEqual(
			[first, second],
			aggregate.InnerExceptions.ToArray(),
			SequenceOrder.InAnyOrder
		);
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
		Task observation = TaskFaultObserver.ObserveAsync(
			Task.FromException(new InvalidOperationException("boom")),
			_ => throw new FormatException("reporter")
		);

		await observation.ConfigureAwait(false);

		Assert.IsTrue(observation.IsCompletedSuccessfully);
	}

	[TestMethod]
	public void ObserveAsync_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => TaskFaultObserver.ObserveAsync(null!, _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => TaskFaultObserver.ObserveAsync(Task.CompletedTask, null!));
	}

	[TestMethod]
	public void GetFault_TaskWithOneFault_IsThatException()
	{
		var failure = new InvalidOperationException("boom");
		Assert.AreSame(failure, TaskFaultObserver.GetFault(Task.FromException(failure)));
	}

	[TestMethod]
	public void GetFault_TaskWithNestedAggregates_FlattensToTheOnlyException()
	{
		var failure = new InvalidOperationException("boom");
		var source = new TaskCompletionSource();

		source.SetException(new AggregateException(new AggregateException(failure)));

		Assert.AreSame(failure, TaskFaultObserver.GetFault(source.Task));
	}

	[TestMethod]
	public void GetFault_TaskWithSeveralFaults_IsTheFlattenedAggregate()
	{
		var first = new InvalidOperationException("first");
		var second = new ArgumentException("second");

		AggregateException aggregate = Assert.IsInstanceOfType<AggregateException>(
			TaskFaultObserver.GetFault(Task.WhenAll(Task.FromException(first), Task.FromException(second)))
		);

		Assert.AreSequenceEqual(
			[first, second],
			aggregate.InnerExceptions.ToArray(),
			SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public void GetFault_TaskThatDidNotFault_IsNull()
	{
		Assert.IsNull(TaskFaultObserver.GetFault(Task.CompletedTask));
		Assert.IsNull(TaskFaultObserver.GetFault(new TaskCompletionSource().Task));
		Assert.IsNull(TaskFaultObserver.GetFault(Task.FromCanceled(new CancellationToken(canceled: true))));
	}

	[TestMethod]
	public void GetFault_TaskFaultedWithACancellation_StillGivesTheException()
	{
		var cancellation = new OperationCanceledException();
		Assert.AreSame(cancellation, TaskFaultObserver.GetFault(Task.FromException(cancellation)));
	}

	[TestMethod]
	public void GetFault_NullTask_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => TaskFaultObserver.GetFault(null!));
}
