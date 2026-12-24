using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.Views.Coordination.ViewSynchronizer;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the publication of the views: the apply of each edit a view raises, and the wait that a host asks
/// for until the store applied what the views published.
/// </summary>
/// <remarks>
/// <para>
/// A view that publishes its own edits raises <see cref="IDocumentView.ApplyRequested"/>, and the runner applies
/// the edit to the store without blocking the raising view.
/// </para>
/// <para>
/// The runner tracks the applies in flight, so a publication that a host asks for completes
/// only after them. It reports a view that cannot publish, that throws or that holds a conflict as <c>Blocked</c>,
/// and a token that the caller canceled as <c>Canceled</c>.
/// </para>
/// </remarks>
internal sealed class PublicationRunner
{
	private static readonly DocumentViewCoordinatorPublicationResult s_canceled = new(DocumentViewSynchronizationResult.Canceled);

	private readonly IDocumentStore _store;
	private readonly ViewTracker _views;
	private readonly ViewSynchronizer _synchronizer;
	private readonly ViewDispatcher _dispatch;
	private readonly CoordinatorOperationRunner _operations;
	private readonly InFlightApplyTracker _applies = new();

	internal PublicationRunner(
		IDocumentStore store,
		ViewTracker views,
		ViewSynchronizer synchronizer,
		ViewDispatcher dispatch,
		CoordinatorOperationRunner operations
	)
	{
		_store = store;
		_views = views;
		_synchronizer = synchronizer;
		_dispatch = dispatch;
		_operations = operations;
	}

	internal Task<DocumentViewCoordinatorPublicationResult> PublishPendingEditsAsync(DocumentUri documentUri, CancellationToken cancellationToken)
	{
		return _operations.RunAsync(async () =>
		{
			// A canceled token is reported before any view is asked to publish, while the views wait, and before the final check. Once the final
			// check is dispatched, the publication is complete and the call returns its result.
			if (cancellationToken.IsCancellationRequested)
				return s_canceled;

			// The views are registered by the identity policy of the store, so another spelling of the URI reaches them too.
			IDocumentView[] views = _views.GetPeers(documentUri, sourceView: null);

			try
			{
				// A view raises ApplyRequested before its call completes, so every apply is tracked when the section ends, and the caller's token
				// ends the wait for a view whose call completes later.
				await ViewSection
					.RunAsync(_dispatch, section => PublishPendingEdits(section, views, cancellationToken), cancellationToken)
					.ConfigureAwait(false);

				// A view that held a publication back raises it inside the acknowledgment of the earlier one, so the wait repeats until no apply of
				// the views is in flight.
				for (Task applied = _applies.WhenAppliedAsync(views); !applied.IsCompleted; applied = _applies.WhenAppliedAsync(views))
					await applied.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException exception)
				when (cancellationToken.IsCancellationRequested && exception.CancellationToken == cancellationToken)
			{
				return s_canceled;
			}

			if (cancellationToken.IsCancellationRequested)
				return s_canceled;

			// The snapshot is read in the action that follows the final check, so a publication that typing scheduled on the views' thread cannot
			// land between them. A view with a dispatcher of its own answers the check in a later action, and the snapshot is read after the answer.
			List<DocumentViewSynchronizationIssue> blocking = [];
			DocumentSnapshot? published = null;
			bool isTracked = true;

			await ViewSection
				.RunAsync(
					_dispatch,

					section =>
					{
						_synchronizer.CollectBlockingViewIssues(section, views, includeUnsynchronizedState: true, blockingIssues: blocking);

						section.Then(() =>
						{
							if (blocking.Count == 0)
								isTracked = _store.TryGetSnapshot(documentUri, out published);
						});
					}
				)
				.ConfigureAwait(false);

			return blocking.Count == 0
				? new DocumentViewCoordinatorPublicationResult(DocumentViewSynchronizationResult.Synchronized, published) { IsTracked = isTracked }
				: new DocumentViewCoordinatorPublicationResult(DocumentViewSynchronizationResult.Blocked(blocking));
		});
	}

	// The subscription entry point: a raise starts the apply pipeline without blocking the raising
	// view; the outcome reaches the publishing view through AcknowledgeApply.
	internal void HandleApplyRequested(object? sender, ApplyRequestedEventArgs eventArgs)
	{
		if (sender is not IDocumentView sourceView)
			return;

		_applies.Track(sourceView, HandleApplyRequestedAsync(sourceView, eventArgs));
	}

	// Runs inside a dispatched action. A view that throws is recorded as unsynchronized, so the blocking report that follows names it.
	private void PublishPendingEdits(ViewSection section, IDocumentView[] views, CancellationToken cancellationToken)
	{
		foreach (IDocumentView view in views)
		{
			if (view is not IDocumentPublishingView publishingView)
				continue;

			section.Call(
				view: publishingView,
				startAsync: () => PublishAsync(publishingView, cancellationToken),

				completed: failure =>
				{
					if (failure is not null)
						_views.RecordFailure(view, failure);
				},

				unavailable: unavailable => unavailable
			);
		}
	}

	// The cancellation of the caller's token propagates, so the publication ends as canceled; any other failure of the view is returned.
	private static async ValueTask<DocumentOperationFailure?> PublishAsync(IDocumentPublishingView view, CancellationToken cancellationToken)
	{
		try
		{
			await view.PublishPendingEditsAsync(cancellationToken).ConfigureAwait(false);
			return null;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			return new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewPublishFailed, exception.Message, exception);
		}
	}

	// An event-driven apply has no synchronous completion channel back to the raising code, so the publishing view learns the
	// outcome through AcknowledgeApply. A replacement that the store rejects is acknowledged with the current state. A failure
	// thrown by the apply path itself is recorded as unsynchronized view state, and it blocks a delete and a folder delete
	// until a successful refresh clears it.
	private async Task HandleApplyRequestedAsync(IDocumentView sourceView, ApplyRequestedEventArgs eventArgs)
	{
		try
		{
			if (!_views.IsRegisteredAndNotStopping(sourceView))
				return;

			// Callers that need the mutation result call ReplaceAsync directly. The replacement registers a coordinator operation, so
			// a stop still waits for the fire-and-forget call.
			await ReplaceCoreAsync(eventArgs, sourceView).ConfigureAwait(false);
		}
		catch (ObjectDisposedException) when (!_views.IsRegisteredAndNotStopping(sourceView))
		{
			// A stop that began after the registration check rejected the apply. The stop owns the
			// view teardown, so the apply is not recorded as a view failure; a disposed store while
			// the coordinator is still active keeps the registration and falls through to the recording
			// path below.
		}
		catch (Exception exception)
		{
			_views.RecordFailure(
				sourceView,
				new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewApplyFailed, exception.Message, exception)
			);

			// A text view holds its later publications back until this one is acknowledged, and no acknowledgment follows a thrown
			// apply. The call runs before the apply completes, so a save that waits for the apply finds the view free to publish.
			if (sourceView is DocumentTextViewBase textView && _views.IsRegisteredAndNotStopping(sourceView))
				await EndLostPublicationAsync(textView, eventArgs.Request).ConfigureAwait(false);
		}
	}

	// A dispatcher that faults here leaves the publication in flight, so the view stays recorded as unsynchronized with that fault, and the apply
	// still completes: a later wait on the applies of the view never rethrows the fault of an earlier one.
	private async Task EndLostPublicationAsync(DocumentTextViewBase view, DocumentReplaceRequest request)
	{
		try
		{
			await ViewSection
				.RunAsync(
					_dispatch,

					section =>
						section.Call(
							view,
							startAsync: () => EndLostPublicationOnViewAsync(view, request),
							completed: () => { },
							unavailable: unavailable => _views.RecordFailure(view, unavailable)
						)
				)
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			_views.RecordFailure(view, new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewApplyFailed, exception.Message, exception));
		}
	}

	private static ValueTask EndLostPublicationOnViewAsync(DocumentTextViewBase view, DocumentReplaceRequest request)
	{
		view.EndLostPublication(request);
		return ValueTask.CompletedTask;
	}

	private Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> ReplaceCoreAsync(
		ApplyRequestedEventArgs eventArgs,
		IDocumentView sourceView
	)
	{
		return _operations.RunAsync(async () =>
		{
			if (!_views.IsRegisteredAndNotStopping(sourceView))
				throw new InvalidOperationException("A detached view published a document replacement.");

			// The store mutation runs on the caller's context, matching the other coordinator store
			// calls; the synchronizer carries the view acknowledgment and the peer refreshes in one
			// dispatched action, so no view access runs outside the dispatcher.
			DocumentMutationResult result = _store.Replace(eventArgs.Request);
			_views.ObserveSnapshot(result.Snapshot);

			if (result.Outcome == DocumentMutationOutcome.Changed && result.Snapshot is { } published)
				_views.NoteTyping(published, eventArgs.Typing ?? DocumentTypingContext.FindLast(sourceView));

			List<DocumentViewSynchronizationIssue> failedViewIssues = await _synchronizer
				.AcknowledgeReplacementAsync(result, sourceView)
				.ConfigureAwait(false);

			return DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore(result, ComposeSynchronization(failedViewIssues));
		});
	}
}
