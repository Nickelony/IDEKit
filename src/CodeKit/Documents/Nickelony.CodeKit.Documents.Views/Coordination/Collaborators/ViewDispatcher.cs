using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Routes the steps and view calls of a coordinator operation to the dispatcher that runs them.</summary>
/// <remarks>
/// <para>
/// The coordinator's own steps run on the coordinator's dispatcher, so its state is read and changed only in actions
/// of that dispatcher.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A view that implements <see cref="IDocumentDispatcherView"/> and whose dispatcher is not the thread
/// that runs the coordinator's step is remote. Every call to a remote view starts as one action on its dispatcher,
/// and the step continues in a new action of the coordinator's dispatcher once the view's task completes,
/// so <see cref="ViewSection"/> treats that call as one that completes later.
/// </description>
/// </item>
/// <item>
/// <description>
/// A call to any other view starts inline in the coordinator's action, and a remote dispatcher runs
/// nothing but view code.
/// </description>
/// </item>
/// <item>
/// <description>
/// A remote dispatcher that refuses the action, as the dispatcher of a closed window does, fails that view's
/// call and no other. The call then completes with the result that its caller built for a refusal,
/// which carries <see cref="DocumentViewOperationFailureCodes.ViewDispatcherUnavailable"/>, instead of faulting
/// the operation.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class ViewDispatcher
{
	private readonly ViewActionDispatcher _invokeOnCoordinatorAsync;
	private readonly IUiDispatcher? _coordinatorDispatcher;
	private readonly Func<Action, Action> _carry;

	/// <param name="invokeOnCoordinatorAsync">The delegate that runs an action on the coordinator's dispatcher.</param>
	/// <param name="coordinatorDispatcher">
	/// The coordinator's dispatcher, which a view that carries the same instance is called on without asking
	/// the instance for its thread, or <see langword="null"/> when the dispatcher is not an instance.
	/// </param>
	/// <param name="carry">
	/// Wraps an action so that it carries the stop mark of the operation that hands it to a dispatcher,
	/// or <see langword="null"/> to hand it over as it is.
	/// </param>
	/// <param name="lifetimeToken">
	/// The token that is canceled when the coordinator starts to stop, which every view call observes.
	/// </param>
	internal ViewDispatcher(
		ViewActionDispatcher invokeOnCoordinatorAsync,
		IUiDispatcher? coordinatorDispatcher = null,
		Func<Action, Action>? carry = null,
		CancellationToken lifetimeToken = default
	)
	{
		_invokeOnCoordinatorAsync = invokeOnCoordinatorAsync;
		_coordinatorDispatcher = coordinatorDispatcher;
		_carry = carry ?? (action => action);

		Lifetime = lifetimeToken;
	}

	/// <summary>The token that is canceled when the coordinator starts to stop.</summary>
	internal CancellationToken Lifetime { get; }

	/// <summary>Runs an action on the coordinator's dispatcher.</summary>
	/// <param name="action">The action that reads or changes the coordinator's state.</param>
	/// <returns>A task that completes after the action has run.</returns>
	internal Task InvokeAsync(Action action) => _invokeOnCoordinatorAsync(action);

	/// <summary>Starts a view call where the view's members may run.</summary>
	/// <typeparam name="T">The result type of the call.</typeparam>
	/// <param name="view">The view the call is for.</param>
	/// <param name="callAsync">The call, which touches only the members of <paramref name="view"/>.</param>
	/// <param name="unavailable">
	/// Builds the result of the call when the dispatcher of <paramref name="view"/> refuses it, from the failure
	/// that says so.
	/// </param>
	/// <returns>
	/// The task of the call, which is the task of an action on the view's dispatcher when the view is remote.
	/// </returns>
	internal ValueTask<T> StartAsync<T>(IDocumentView view, Func<ValueTask<T>> callAsync, Func<DocumentOperationFailure, T> unavailable) =>
		FindRemote(view) is { } remote ? new ValueTask<T>(StartRemoteAsync(remote, callAsync, unavailable)) : callAsync();

	/// <summary>Starts a view call that returns no result where the view's members may run.</summary>
	/// <param name="view">The view the call is for.</param>
	/// <param name="callAsync">The call, which touches only the members of <paramref name="view"/>.</param>
	/// <returns>
	/// The task of the call, which runs as an action on the view's dispatcher when the view is remote.
	/// The result is <see langword="null"/> when the call ran, and the failure when the dispatcher
	/// of <paramref name="view"/> refused it.
	/// </returns>
	internal ValueTask<DocumentOperationFailure?> StartAsync(IDocumentView view, Func<ValueTask> callAsync)
	{
		return FindRemote(view) is { } remote
			? new ValueTask<DocumentOperationFailure?>(StartRemoteAsync(remote, () => CompleteAsync(callAsync), failure => failure))
			: CompleteAsync(callAsync);
	}

	private static async ValueTask<DocumentOperationFailure?> CompleteAsync(Func<ValueTask> callAsync)
	{
		await callAsync().ConfigureAwait(false);
		return null;
	}

	// The call starts inline when the view has no dispatcher of its own, carries the coordinator's dispatcher, or owns the thread that runs the step.
	private IUiDispatcher? FindRemote(IDocumentView view)
	{
		if (view is not IDocumentDispatcherView { Dispatcher: { } dispatcher } || ReferenceEquals(dispatcher, _coordinatorDispatcher))
			return null;

		return dispatcher.CheckAccess() ? null : dispatcher;
	}

	private Task<T> StartRemoteAsync<T>(IUiDispatcher remote, Func<ValueTask<T>> callAsync, Func<DocumentOperationFailure, T> unavailable)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		Task invoked;

		try
		{
			invoked = remote.InvokeAsync(_carry(() => Forward(callAsync, completion)));
		}
		catch (Exception exception)
		{
			completion.TrySetResult(unavailable(Refusal(exception)));
			return completion.Task;
		}

		// A dispatcher that never runs the action cancels or faults its task, and the call then ends with the result for a refusal.
		if (!invoked.IsCompletedSuccessfully)
			_ = EndWithDispatcherAsync(invoked, completion, unavailable);

		return completion.Task;
	}

	private static async Task EndWithDispatcherAsync<T>(
		Task invoked,
		TaskCompletionSource<T> completion,
		Func<DocumentOperationFailure, T> unavailable
	)
	{
		try
		{
			await invoked.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			completion.TrySetResult(unavailable(Refusal(exception)));
		}
	}

	private static DocumentOperationFailure Refusal(Exception exception) =>
		new(DocumentViewOperationFailureCodes.ViewDispatcherUnavailable, "The dispatcher of the view did not run the call.", exception);

	// Runs on the dispatcher of the view: it starts the call, and a call that has not completed finishes the task from wherever it resumes.
	private static void Forward<T>(Func<ValueTask<T>> callAsync, TaskCompletionSource<T> completion)
	{
		ValueTask<T> started;

		try
		{
			started = callAsync();
		}
		catch (Exception exception)
		{
			completion.TrySetException(exception);
			return;
		}

		if (started.IsCompleted)
		{
			Finish(started, completion);
			return;
		}

		_ = FinishLaterAsync(started, completion);
	}

	private static void Finish<T>(ValueTask<T> call, TaskCompletionSource<T> completion)
	{
		try
		{
			completion.TrySetResult(call.GetAwaiter().GetResult());
		}
		catch (Exception exception)
		{
			completion.TrySetException(exception);
		}
	}

	private static async Task FinishLaterAsync<T>(ValueTask<T> call, TaskCompletionSource<T> completion)
	{
		try
		{
			completion.TrySetResult(await call.ConfigureAwait(false));
		}
		catch (Exception exception)
		{
			completion.TrySetException(exception);
		}
	}
}
