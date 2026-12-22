using System.Runtime.ExceptionServices;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Calls the checks and the two directions of an entry on the dispatcher that the entry or its history names.
/// </summary>
/// <remarks>
/// An entry that names a dispatcher starts on that thread and continues on the context
/// of the caller, so the entry resumes after its own awaits wherever it chose. The marker of the run in flight is set
/// again inside the dispatcher call, because a dispatcher need not carry the execution context of the caller.
/// </remarks>
internal static class UndoEntryInvoker
{
	internal static ValueTask<UndoReadiness> CheckAsync(UndoTracker tracker, UndoChange change, bool redo, CancellationToken cancellationToken)
	{
		IUndoEntry entry = change.Entry;
		IUiDispatcher? dispatcher = entry.Dispatcher ?? change.FallbackDispatcher;

		return redo
			? InvokeOnDispatcherAsync(tracker, dispatcher, () => entry.CheckRedoAsync(cancellationToken))
			: InvokeOnDispatcherAsync(tracker, dispatcher, () => entry.CheckUndoAsync(cancellationToken));
	}

	internal static async ValueTask RunAsync(UndoTracker tracker, UndoChange change, bool redo, CancellationToken cancellationToken)
	{
		IUndoEntry entry = change.Entry;

		_ = await InvokeOnDispatcherAsync(
				tracker,
				entry.Dispatcher ?? change.FallbackDispatcher,

				async () =>
				{
					if (redo)
						await entry.RedoAsync(cancellationToken).ConfigureAwait(true);
					else
						await entry.UndoAsync(cancellationToken).ConfigureAwait(true);

					return true;
				}
			)
			.ConfigureAwait(true);
	}

	private static async ValueTask<TResult> InvokeOnDispatcherAsync<TResult>(
		UndoTracker tracker,
		IUiDispatcher? dispatcher,
		Func<ValueTask<TResult>> operationAsync
	)
	{
		if (dispatcher is null || dispatcher.CheckAccess())
			return await operationAsync().ConfigureAwait(true);

		UndoRunner? run = tracker.CurrentRun;
		Task<TResult>? started = null;
		ExceptionDispatchInfo? thrown = null;

		await dispatcher
			.InvokeAsync(() =>
			{
				UndoRunner? before = tracker.RawRun;
				tracker.MarkRun(run);

				try
				{
					started = operationAsync().AsTask();
				}
				catch (Exception exception)
				{
					thrown = ExceptionDispatchInfo.Capture(exception);
				}
				finally
				{
					// The flow of the operation keeps the marker it captured at its first await, and the thread of the dispatcher goes back to what it had.
					tracker.MarkRun(before);
				}
			})
			.ConfigureAwait(true);

		thrown?.Throw();
		return await (started ?? throw new InvalidOperationException("The dispatcher completed the call without running it.")).ConfigureAwait(true);
	}
}
