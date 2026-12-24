using System.Runtime.ExceptionServices;

namespace Nickelony.Toolkit.Undo;

/// <summary>Calls an entry on the dispatcher that the entry or its history names.</summary>
/// <remarks>
/// An entry that names a dispatcher starts on that thread and continues on the context of the caller, so the entry resumes
/// after its own awaits wherever it chose.
/// </remarks>
internal static class UndoEntryInvoker
{
	/// <summary>Runs an operation of an entry and marks its flow as that of the run.</summary>
	/// <exception cref="UndoRefusedException">The dispatcher took no call, so the operation did not begin.</exception>
	internal static async ValueTask<TResult> InvokeAsync<TResult>(
		UndoTracker tracker,
		UndoRun run,
		UndoChange change,
		Func<ValueTask<TResult>> operationAsync
	)
	{
		run.Enter(change.Entry);

		IUiDispatcher? dispatcher = change.Entry.Dispatcher ?? change.FallbackDispatcher;
		Task<TResult>? started = null;
		ExceptionDispatchInfo? thrown = null;

		if (dispatcher is null || dispatcher.CheckAccess())
			Start();
		else
		{
			try
			{
				await dispatcher.InvokeAsync(Start).ConfigureAwait(true);
			}
			catch (Exception exception) when (started is null && thrown is null)
			{
				throw NotTaken(tracker.Host.ReadMessage(exception));
			}
		}

		thrown?.Throw();
		return await (started ?? throw NotTaken("it completed the call without running it")).ConfigureAwait(true);

		// The flow of the operation keeps the marker that it captures at its first await, so the marker is set for each call: a dispatcher need not
		// carry the execution context of the caller, and a caller can have suppressed the flow of its own.
		void Start()
		{
			UndoRunMark? before = UndoRun.OfFlow.Value;
			bool isSuppressed = ExecutionContext.IsFlowSuppressed();

			if (isSuppressed)
				ExecutionContext.RestoreFlow();

			UndoRun.OfFlow.Value = new UndoRunMark(run);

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
				UndoRun.OfFlow.Value = before;

				if (isSuppressed)
					_ = ExecutionContext.SuppressFlow();
			}
		}

		UndoRefusedException NotTaken(string reason) =>
			new(UndoReadiness.Blocked($"The dispatcher of '{change.Description}' did not take the call: {reason}"));
	}
}
