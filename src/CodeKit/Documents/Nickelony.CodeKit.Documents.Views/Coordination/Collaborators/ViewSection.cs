using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// One dispatched section of a coordinator operation: the code that reads, checks and calls views as a single step,
/// and the steps that follow the calls of a view that has not completed.
/// </summary>
/// <remarks>
/// <para>
/// The section code starts every view call inside a dispatched action of the coordinator's dispatcher,
/// and a call to a view with a dispatcher of its own starts on that dispatcher. A call that completed by the time
/// it returned runs its continuation at once, in the same action, so a view that completes synchronously keeps
/// the whole section atomic. A call that has not completed is awaited outside the dispatcher, and its continuation runs
/// in a new dispatched action, so the coordinator's state is never touched off the coordinator's dispatcher.
/// </para>
/// <para>
/// <see cref="Then"/> orders the steps that depend on the calls before it. Call it only from the section code
/// or from another <see cref="Then"/> step, never from a call continuation, and call it last in the code that started
/// the calls it waits for.
/// </para>
/// </remarks>
internal sealed class ViewSection
{
	private readonly ViewDispatcher _dispatch;
	private readonly CancellationToken _cancellationToken;
	private readonly Queue<CallEntry> _calls = new();
	private readonly Queue<Action> _steps = new();

	private ViewSection(ViewDispatcher dispatch, CancellationToken cancellationToken)
	{
		_dispatch = dispatch;
		_cancellationToken = cancellationToken;
	}

	/// <summary>
	/// The token that is canceled when the coordinator starts to stop, for a call that no caller may cancel.
	/// </summary>
	internal CancellationToken Lifetime => _dispatch.Lifetime;

	/// <summary>
	/// Whether the code that runs now was resumed after a view call that had not completed, so a state it read
	/// before the call may have changed.
	/// </summary>
	internal bool IsResumed { get; private set; }

	/// <summary>
	/// Runs a section: the dispatched action that holds the section code, then the actions that resume it after pending
	/// view calls.
	/// </summary>
	/// <param name="dispatch">
	/// The dispatch that runs the section on the coordinator's dispatcher and starts the calls where the views may run.
	/// </param>
	/// <param name="section">The section code, which runs in a dispatched action.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the wait for a view call that has not completed, and that the calls
	/// of the section observe, linked with the lifetime of the coordinator.
	/// </param>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled while a view call had not completed.
	/// </exception>
	internal static async Task RunAsync(ViewDispatcher dispatch, Action<ViewSection> section, CancellationToken cancellationToken = default)
	{
		CancellationTokenSource? linked = cancellationToken.CanBeCanceled
			? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, dispatch.Lifetime)
			: null;

		try
		{
			ViewSection viewSection = new(dispatch, linked?.Token ?? dispatch.Lifetime);

			await dispatch.InvokeAsync(() => section(viewSection)).ConfigureAwait(false);
			await viewSection.DrainAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// A call the section abandoned keeps the token, so the cancellation that ended the wait reaches the view even when the wait ended
			// before the link propagated it.
			if (cancellationToken.IsCancellationRequested)
				linked?.Cancel();

			linked?.Dispose();
		}
	}

	/// <summary>
	/// Starts a call to a view where its members may run, and runs <paramref name="completed"/> with its result.
	/// </summary>
	/// <typeparam name="T">The result type of the call.</typeparam>
	/// <param name="view">The view the call is for.</param>
	/// <param name="start">The call, which touches only the members of <paramref name="view"/>.</param>
	/// <param name="completed">
	/// The continuation, which runs inside a dispatched action of the coordinator's dispatcher.
	/// </param>
	/// <param name="unavailable">
	/// Builds the result that <paramref name="completed"/> receives when the dispatcher of <paramref name="view"/>
	/// refuses the call, from the failure that says so.
	/// </param>
	/// <remarks>
	/// A call to a view with a dispatcher of its own starts on that dispatcher, so it has not completed
	/// when this member returns and the continuation runs in a later action. A call to any other view starts inline
	/// in the running action.
	/// </remarks>
	internal void Call<T>(IDocumentView view, Func<ValueTask<T>> start, Action<T> completed, Func<DocumentOperationFailure, T> unavailable) =>
		Call(_dispatch.StartAsync(view, start, unavailable), completed);

	/// <summary>
	/// Starts a call to a view that observes the token of the section, and runs <paramref name="completed"/>
	/// with its result.
	/// </summary>
	/// <typeparam name="T">The result type of the call.</typeparam>
	/// <param name="view">The view the call is for.</param>
	/// <param name="start">
	/// The call, which receives the token of the section and touches only the members of <paramref name="view"/>.
	/// </param>
	/// <param name="completed">
	/// The continuation, which runs inside a dispatched action of the coordinator's dispatcher.
	/// </param>
	/// <param name="unavailable">
	/// Builds the result that <paramref name="completed"/> receives when the dispatcher of <paramref name="view"/>
	/// refuses the call, from the failure that says so.
	/// </param>
	/// <remarks>
	/// The token of the section is canceled when the token that started the section is canceled
	/// and when the coordinator starts to stop.
	/// </remarks>
	internal void Call<T>(
		IDocumentView view,
		Func<CancellationToken, ValueTask<T>> start,
		Action<T> completed,
		Func<DocumentOperationFailure, T> unavailable
	)
	{
		Call(view, start: () => start(_cancellationToken), completed, unavailable);
	}

	/// <summary>
	/// Starts a call to a view where its members may run, and runs <paramref name="completed"/> after it.
	/// </summary>
	/// <param name="view">The view the call is for.</param>
	/// <param name="start">The call, which touches only the members of <paramref name="view"/>.</param>
	/// <param name="completed">
	/// The continuation, which runs inside a dispatched action of the coordinator's dispatcher.
	/// </param>
	/// <param name="unavailable">
	/// Receives the failure when the dispatcher of <paramref name="view"/> refuses the call,
	/// in place of <paramref name="completed"/>.
	/// </param>
	internal void Call(IDocumentView view, Func<ValueTask> start, Action completed, Action<DocumentOperationFailure> unavailable)
	{
		Call(
			_dispatch.StartAsync(view, start),

			refusal =>
			{
				if (refusal is null)
					completed();
				else
					unavailable(refusal);
			}
		);
	}

	/// <summary>
	/// Observes a view call and runs <paramref name="completed"/> with its result, inline when the call
	/// already completed.
	/// </summary>
	/// <typeparam name="T">The result type of the call.</typeparam>
	/// <param name="call">The call, started by the caller inside the dispatched action.</param>
	/// <param name="completed">The continuation, which runs inside a dispatched action.</param>
	/// <remarks>
	/// A call that faulted or was canceled rethrows from here, or from the resumed action when it had not completed,
	/// as a synchronous throw of the member would.
	/// </remarks>
	internal void Call<T>(ValueTask<T> call, Action<T> completed)
	{
		if (call.IsCompleted)
		{
			completed(call.GetAwaiter().GetResult());
			return;
		}

		Task<T> task = call.AsTask();
		_calls.Enqueue(new CallEntry(task, () => completed(task.GetAwaiter().GetResult())));
	}

	/// <summary>Runs a step once every call started before it completed, inline when none is pending.</summary>
	/// <param name="step">The step, which runs inside a dispatched action.</param>
	internal void Then(Action step)
	{
		if (_calls.Count == 0 && _steps.Count == 0)
			step();
		else
			_steps.Enqueue(step);
	}

	private async Task DrainAsync(CancellationToken cancellationToken)
	{
		while (_calls.Count > 0)
		{
			CallEntry call = _calls.Dequeue();

			await call.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

			await _dispatch
				.InvokeAsync(() =>
				{
					IsResumed = true;

					try
					{
						call.Complete();
						RunReadySteps();
					}
					finally
					{
						IsResumed = false;
					}
				})
				.ConfigureAwait(false);
		}
	}

	// A step that orders more steps puts them ahead of the steps already waiting, which keeps the order of the section code.
	private void RunReadySteps()
	{
		while (_calls.Count == 0 && _steps.Count > 0)
		{
			Action step = _steps.Dequeue();
			Queue<Action> waiting = new(_steps);

			_steps.Clear();
			step();

			foreach (Action later in waiting)
				_steps.Enqueue(later);
		}
	}

	private sealed record CallEntry(Task Task, Action Complete);
}
