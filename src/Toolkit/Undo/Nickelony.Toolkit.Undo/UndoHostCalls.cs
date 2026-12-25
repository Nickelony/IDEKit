using System.Collections.Concurrent;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Calls the code of the host that nobody asked for by calling the history: the handlers of the events, the questions to an
/// older entry, the disposals, the messages of the exceptions and the reporter of the faults.
/// </summary>
/// <remarks>
/// <para>
/// Each of them runs in the execution context that the tracker was made in. In the flow of the record or the undo that caused
/// it, a handler would read the author of that flow as its own, record into the group of that flow, and leave there what it
/// opens itself.
/// </para>
/// <para>
/// The mark of the run goes along, as every <see cref="ReentryMark{TOperation}"/> does: it says where the call stands and not
/// who made it, and the history has to refuse a call that waits for the run that waits for it. The call is no part of the
/// running entry, so what it records is a step.
/// </para>
/// <para>
/// Each call is contained on its own. One that throws neither reaches the caller of the operation, which changed the lists
/// before it, nor keeps the ones after it from running.
/// </para>
/// </remarks>
internal sealed class UndoHostCalls(Action<Exception>? reportFault)
{
	// What each thread still has to do, by its number, while code of the host that it called runs. No thread reads the queue of another one.
	private readonly ConcurrentDictionary<int, Queue<Action>> _owed = new();

	private readonly CallbackContext _context = CallbackContext.Capture();

	/// <summary>Does what a change owes to the host, after everything that earlier changes on the thread still owe.</summary>
	/// <remarks>
	/// A handler or a disposal can change the lists itself. That call returns with its own calls to the host queued, and the
	/// outermost one makes them, so every handler hears of the changes in their order. Another thread waits for none of it.
	/// </remarks>
	/// <param name="call">Calls the host, where each call is contained.</param>
	internal void Announce(Action call)
	{
		int thread = Environment.CurrentManagedThreadId;

		if (_owed.TryGetValue(thread, out Queue<Action>? outer))
		{
			outer.Enqueue(call);
			return;
		}

		Queue<Action> queue = new([call]);
		_ = _owed.TryAdd(thread, queue);

		try
		{
			while (queue.TryDequeue(out Action? next))
				next();
		}
		finally
		{
			_ = _owed.TryRemove(thread, out _);
		}
	}

	internal void Raise(EventHandler? handlers, object sender)
	{
		foreach (EventHandler handler in handlers?.GetInvocationList().Cast<EventHandler>() ?? [])
			Run(() => handler(sender, EventArgs.Empty));
	}

	internal void Raise<TArgs>(EventHandler<TArgs>? handlers, object sender, TArgs args)
	{
		foreach (EventHandler<TArgs> handler in handlers?.GetInvocationList().Cast<EventHandler<TArgs>>() ?? [])
			Run(() => handler(sender, args));
	}

	/// <summary>Asks an entry whether it takes in a newer one, where an entry that throws takes in nothing.</summary>
	/// <param name="older">The change of the entry that is asked.</param>
	/// <param name="newer">The change of the record.</param>
	/// <returns>
	/// What the entry says about itself once it stands for both, or <see langword="null"/> when it does not.
	/// </returns>
	internal UndoEntryDescriptor? AskToMerge(UndoChange older, UndoChange newer)
	{
		UndoEntryDescriptor? descriptor = null;

		Run(() =>
		{
			if (older.Entry.TryMerge(newer.Entry))
				descriptor = Describe(older);
		});

		return descriptor;
	}

	/// <summary>
	/// Reads again what the entry of a change says about itself, where what it said before stays when it throws.
	/// </summary>
	internal UndoEntryDescriptor Describe(UndoChange change) => new(
		CallbackContainment.RunOrDefault(() => change.Entry.Description, change.Description, ReportFault),
		UndoChange.EstimateBytes(change.Entry, change.Bytes, ReportFault)
	);

	/// <summary>Disposes an entry on its dispatcher.</summary>
	/// <param name="entry">The entry, which left the history.</param>
	/// <param name="fallback">The dispatcher of an entry that names none, or <see langword="null"/> for none.</param>
	internal void Dispose(IUndoEntry entry, IUiDispatcher? fallback)
	{
		if (entry is not IDisposable disposable)
			return;

		Run(() =>
		{
			IUiDispatcher? dispatcher = entry.Dispatcher ?? fallback;

			if (dispatcher is null || dispatcher.CheckAccess())
			{
				disposable.Dispose();
				return;
			}

			// No run waits for a posted call, and a dispatcher that carries the context would take the mark along.
			UndoRun.OfFlow.Value = null;
			dispatcher.Post(() => Run(disposable.Dispose));
		});
	}

	/// <summary>
	/// Reads the message of an exception that code of the host threw, or the name of its type when it has none to give.
	/// </summary>
	internal string ReadMessage(Exception exception)
	{
		string message = exception.GetType().Name;
		Run(() => message = string.IsNullOrWhiteSpace(exception.Message) ? message : exception.Message);

		return message;
	}

	/// <summary>Waits for a task that another thread completes under a lock, and goes on without that lock.</summary>
	/// <remarks>
	/// An await that returns to the context of the host posts to it on the thread that completes the task, and a post is code
	/// of the host. Here the wait ends in the thread pool, so what awaits this method posts from there.
	/// </remarks>
	internal static async Task<TResult> LeaveLockAsync<TResult>(Task<TResult> task) => await task.ConfigureAwait(false);

	/// <summary>
	/// Reports a fault to the host. What the reporter throws itself is dropped, because it would end the operation halfway,
	/// after the document changed and before the lists did.
	/// </summary>
	internal void ReportFault(Exception exception)
	{
		if (reportFault is not null)
			_ = CallbackContainment.TryRun(() => RunApart(() => reportFault(exception)), static _ => { });
	}

	private void Run(Action callback) => _ = CallbackContainment.TryRun(() => RunApart(callback), ReportFault);

	private void RunApart(Action callback)
	{
		_context.Run(() =>
		{
			UndoRun.LeaveEntry();
			callback();
		});
	}
}
