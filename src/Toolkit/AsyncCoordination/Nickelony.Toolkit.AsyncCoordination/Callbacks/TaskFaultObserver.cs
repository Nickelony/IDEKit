namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// Observes a task that nobody awaits, so its fault reaches a delegate of the caller instead of surfacing
/// as an unobserved task exception.
/// </summary>
/// <remarks>
/// <para>
/// The caller passes the call that reports the fault, so the helper needs no logger and every package keeps its own log
/// text and level.
/// </para>
/// <para>
/// A task that ends by cancellation is expected and is never reported, whether it was canceled
/// or faulted with an <see cref="OperationCanceledException"/>. An exception thrown by the reporter is contained,
/// because the observation runs on the thread that completed the task, where nothing is left to receive it.
/// </para>
/// </remarks>
public static class TaskFaultObserver
{
	/// <summary>
	/// Reports the fault of a task to a delegate once the task completes, and reports nothing for a task that succeeds
	/// or is canceled.
	/// </summary>
	/// <param name="task">The task nobody awaits.</param>
	/// <param name="reportFault">
	/// Receives the exception of the faulted task: its only exception, or the flattened
	/// <see cref="AggregateException"/> when it has several.
	/// </param>
	/// <returns>
	/// A task that completes once the observation has finished, after <paramref name="reportFault"/> returned
	/// for a faulted task, and never faults.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="task"/> or <paramref name="reportFault"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <paramref name="reportFault"/> runs on the thread that completed <paramref name="task"/>, or on the calling
	/// thread when the task is already complete.
	/// </remarks>
	public static Task ObserveAsync(Task task, Action<Exception> reportFault)
	{
		ArgumentNullException.ThrowIfNull(task);
		ArgumentNullException.ThrowIfNull(reportFault);

		return task.ContinueWith(
			continuationAction: completedTask => Report(completedTask, reportFault),
			cancellationToken: CancellationToken.None,
			continuationOptions: TaskContinuationOptions.ExecuteSynchronously,
			scheduler: TaskScheduler.Default
		);
	}

	/// <summary>Returns the exception to report for a task that faulted.</summary>
	/// <param name="task">The task to inspect.</param>
	/// <returns>
	/// The only exception of the faulted task, or its flattened <see cref="AggregateException"/> when it has several;
	/// <see langword="null"/> when the task has not faulted.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// This is the exception that <see cref="ObserveAsync"/> reports, without its filter for cancellation, for a caller
	/// that observes a task itself and needs the same exception to log.
	/// </remarks>
	public static Exception? GetFault(Task task)
	{
		ArgumentNullException.ThrowIfNull(task);

		if (task.Exception is not { } aggregateException)
			return null;

		AggregateException flattened = aggregateException.Flatten();
		return flattened.InnerExceptions.Count == 1 ? flattened.InnerExceptions[0] : flattened;
	}

	private static void Report(Task completedTask, Action<Exception> reportFault)
	{
		if (GetFault(completedTask) is not { } fault || fault is OperationCanceledException)
			return;

		try
		{
			reportFault(fault);
		}
		catch (Exception)
		{
			// The reporter is the only receiver of the fault, so a fault of its own has nowhere left to go.
		}
	}
}
