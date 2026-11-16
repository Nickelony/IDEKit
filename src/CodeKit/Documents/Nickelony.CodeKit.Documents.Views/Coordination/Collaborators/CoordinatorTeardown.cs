using Nickelony.Toolkit.AsyncCoordination.Teardown;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the ordered shutdown of a coordinator: it rejects new operations, waits for the active ones,
/// closes the registered views and raises the close of their documents.
/// </summary>
/// <remarks>
/// The first call marks the coordinator stopping and captures the active operations
/// under the coordinator's lock, and the stop task it records is the one every later call observes. A view is released
/// through the dispatcher, so an empty registration set never invokes it. The registrations are drained under the lock
/// before any view is closed, and new operations are refused by then, so a view whose close completes later is closed
/// with nothing left to attach to it or to call it; the stop completes after every close completed.
/// </remarks>
internal sealed class CoordinatorTeardown
{
	private readonly object _syncRoot;
	private readonly CancellationTokenSource _lifetime;
	private readonly StopGate<Task> _stopGate;
	private readonly ViewTracker _views;
	private readonly ViewDispatcher _dispatch;
	private readonly AttachedDocumentChangeForwarder _attachedChanges;

	/// <param name="syncRoot">The coordinator's lock, which orders the stop gate and the view tracker.</param>
	/// <param name="lifetime">
	/// The source of the token that every view call observes, which the stop cancels before it waits
	/// for the operations.
	/// </param>
	/// <param name="stopGate">The coordinator's stop gate, which tracks the active operations.</param>
	/// <param name="views">The tracker of the registered views, which the teardown drains.</param>
	/// <param name="dispatch">The delegate that runs actions where view access is legal.</param>
	/// <param name="attachedChanges">
	/// The forwarder that raises the close of each attached document after its views closed.
	/// </param>
	internal CoordinatorTeardown(
		object syncRoot,
		CancellationTokenSource lifetime,
		StopGate<Task> stopGate,
		ViewTracker views,
		ViewDispatcher dispatch,
		AttachedDocumentChangeForwarder attachedChanges
	)
	{
		_syncRoot = syncRoot;
		_lifetime = lifetime;
		_stopGate = stopGate;
		_views = views;
		_dispatch = dispatch;
		_attachedChanges = attachedChanges;
	}

	/// <summary>Begins the shutdown, or joins the one that is running.</summary>
	/// <returns>A task that completes when the shutdown has finished.</returns>
	/// <exception cref="InvalidOperationException">The call runs inside an active operation.</exception>
	internal Task StopAsync()
	{
		Task stopTask;
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		IReadOnlyList<Task> activeOperations = [];

		lock (_syncRoot)
		{
			if (
				!_stopGate.TryStop(
					operations =>
					{
						activeOperations = operations;
						return completion.Task;
					},

					out stopTask
				)
			)
			{
				return stopTask;
			}
		}

		CancelLifetime();

		_ = StopCoreAsync(activeOperations, completion);
		return stopTask;
	}

	// The view calls of the active operations learn that the coordinator stops, so a view that waits on a remote editor ends its call and the
	// operation can end. A callback that throws must not keep the stop from running; the teardown has no logger to report it through.
	private void CancelLifetime()
	{
		try
		{
			_lifetime.Cancel();
		}
		catch (AggregateException)
		{
			// The stop goes on.
		}
	}

	private async Task StopCoreAsync(IReadOnlyList<Task> activeOperations, TaskCompletionSource completion)
	{
		try
		{
			if (activeOperations.Count > 0)
				await Task.WhenAll(activeOperations).ConfigureAwait(false);

			KeyValuePair<IDocumentView, ViewEntry>[] registeredViews;

			lock (_syncRoot)
				registeredViews = _views.Drain();

			// Views are released through the dispatcher; an empty registration set never
			// invokes it, so teardown does not depend on a dispatcher with nothing to run.
			if (registeredViews.Length > 0)
			{
				await ViewSection
					.RunAsync(
						_dispatch,

						section =>
						{
							foreach ((IDocumentView view, ViewEntry registration) in registeredViews)
								ReleaseContained(section, view, registration);
						}
					)
					.ConfigureAwait(false);
			}

			await _attachedChanges.RaisePendingAsync().ConfigureAwait(false);
			completion.TrySetResult();
		}
		catch (Exception exception)
		{
			completion.TrySetException(exception);
		}
		finally
		{
			_lifetime.Dispose();
		}
	}

	// Whatever one view throws, from its event accessor, its dispatcher or its close, must not fault the memoized stop task for later callers,
	// and the teardown has no logger or result to report it through; the remaining views are still unsubscribed and closed.
	private static void ReleaseContained(ViewSection section, IDocumentView view, ViewEntry registration)
	{
		try
		{
			view.ApplyRequested -= registration.Forwarder.Handler;
		}
		catch (Exception)
		{
			// The view is closed below all the same.
		}

		try
		{
			section.Call(view, start: () => CloseContainedAsync(view, section.Lifetime), completed: () => { }, unavailable: _ => { });
		}
		catch (Exception)
		{
			// The other views are released all the same.
		}
	}

	// A view whose close throws, synchronously or through its task, is contained for the same reason as a throwing event accessor.
	private static async ValueTask CloseContainedAsync(IDocumentView view, CancellationToken cancellationToken)
	{
		try
		{
			await view.CloseAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The teardown has no logger or result to report the fault through.
		}
	}
}
