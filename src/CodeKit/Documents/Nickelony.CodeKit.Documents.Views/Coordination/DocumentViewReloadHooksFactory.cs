using System.Runtime.ExceptionServices;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Creates the hooks that let a <see cref="FileReloadCoordinator{TDecision}"/> reload the documents
/// of a view coordinator.
/// </summary>
public static class DocumentViewReloadHooksFactory
{
	/// <summary>
	/// Creates hooks that reload a changed file through the coordinator, so every view of its document follows
	/// the disk.
	/// </summary>
	/// <param name="coordinator">The coordinator whose documents and views the reloads keep in step.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the views,
	/// which is the one the coordinator was constructed with. The hooks start <paramref name="decideConflictAsync"/>
	/// and <paramref name="reportFailureAsync"/> on it, so each may show a dialog.
	/// </param>
	/// <param name="decideConflictAsync">
	/// Answers how to resolve a file that changed on disk while its document had unsaved changes; an answer of
	/// <see langword="null"/> keeps the conflict, which <paramref name="reportFailureAsync"/> then receives.
	/// It starts on the dispatcher thread.
	/// </param>
	/// <param name="reportFailureAsync">
	/// Receives a reload that failed and a conflict that stayed,
	/// or <see langword="null"/> to report nothing. It starts on the dispatcher thread.
	/// </param>
	/// <param name="reportReloadedAsync">
	/// Receives a reload that replaced the text of a document, with the snapshot
	/// before and the snapshot after, or <see langword="null"/> to report nothing. It starts on the dispatcher
	/// thread once every view follows the file, and the reload pass waits for it. A fault of the callback
	/// does not fail the pass, because the hooks post it to the dispatcher, where the toolkit's unhandled-exception
	/// handler sees it.
	/// </param>
	/// <param name="reportResolutionAsync">
	/// Receives the result of each conflict resolution that the coordinator answered, whatever its outcome, or
	/// <see langword="null"/> to observe none. It starts on the dispatcher thread after every view follows the
	/// resolution, and the reload pass waits for it. A fault of the callback does not fail the pass, because the hooks
	/// post it to the dispatcher, as they do for <paramref name="reportReloadedAsync"/>.
	/// </param>
	/// <param name="reportPassFaultAsync">
	/// Receives the exception that faulted a pass started by
	/// <see cref="FileReloadCoordinator{TDecision}.StartProcessingQueuedFilesAsync"/>, or <see langword="null"/> to
	/// report nothing. It starts on the dispatcher thread, so it may show a message; it is not serialized, so it may
	/// run while the report of another pass is still open. An exception that it throws is dropped.
	/// </param>
	/// <returns>
	/// The hooks; a host observes a reload through <paramref name="reportReloadedAsync"/> and a resolution through
	/// <paramref name="reportResolutionAsync"/>, for example to move a change-marker baseline, instead of wrapping
	/// them.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/>, <paramref name="dispatcher"/> or <paramref name="decideConflictAsync"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A reload first has the views
	/// publish the edits they hold back (<see cref="IDocumentViewCoordinator.PublishPendingEditsAsync"/>),
	/// so the store compares the file with the text
	/// the user sees and reports a changed file under unsaved text as a conflict. The reload and the resolution
	/// touch a view only through the coordinator's own dispatch, so they need no marshaling here. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreConcurrencyGuide.md#reload-coordination">document store concurrency guide</see>
	/// describes a reload that views blocked and a resolution that left a view unsynchronized.
	/// </remarks>
	public static FileReloadHooks<DocumentConflictResolutionMode?> Create(
		IDocumentViewCoordinator coordinator,
		IUiDispatcher dispatcher,
		Func<DocumentReloadResult, CancellationToken, Task<DocumentConflictResolutionMode?>> decideConflictAsync,
		Func<DocumentReloadResult, CancellationToken, Task>? reportFailureAsync = null,
		Func<DocumentSnapshot, DocumentSnapshot, CancellationToken, Task>? reportReloadedAsync = null,
		Func<DocumentConflictResolutionResult, CancellationToken, Task>? reportResolutionAsync = null,
		Func<Exception, CancellationToken, Task>? reportPassFaultAsync = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(decideConflictAsync);

		return new FileReloadHooks<DocumentConflictResolutionMode?>
		{
			ReloadDocumentAsync = (filePath, cancellationToken) => ReloadAsync(coordinator, dispatcher, reportReloadedAsync, filePath, cancellationToken),
			DecideConflictAsync = (conflict, cancellationToken) => StartOnDispatcherAsync(dispatcher, () => decideConflictAsync(conflict, cancellationToken)),
			ResolveConflictAsync = (conflict, mode, cancellationToken) => ResolveAsync(coordinator, conflict, mode, cancellationToken),

			ReportResolutionAsync = reportResolutionAsync is null
				? null
				: (resolution, cancellationToken) =>
					ReportOnDispatcherAsync(dispatcher, () => reportResolutionAsync(resolution, cancellationToken), cancellationToken),

			ReportPassFaultAsync = reportPassFaultAsync is null
				? null
				: (exception, cancellationToken) =>
					StartOnDispatcherAsync(
						dispatcher,

						async () =>
						{
							await reportPassFaultAsync(exception, cancellationToken).ConfigureAwait(false);
							return true;
						}
					),

			ReportReloadFailureAsync = reportFailureAsync is null
				? null
				: (result, cancellationToken) =>
					StartOnDispatcherAsync(
						dispatcher,

						async () =>
						{
							await reportFailureAsync(result, cancellationToken).ConfigureAwait(false);
							return true;
						}
					),
		};
	}

	private static async Task<DocumentReloadResult> ReloadAsync(
		IDocumentViewCoordinator coordinator,
		IUiDispatcher dispatcher,
		Func<DocumentSnapshot, DocumentSnapshot, CancellationToken, Task>? reportReloadedAsync,
		string filePath,
		CancellationToken cancellationToken
	)
	{
		var documentUri = DocumentUri.FromLocalPath(filePath);

		DocumentViewCoordinatorPublicationResult published = await coordinator
			.PublishPendingEditsAsync(documentUri, cancellationToken)
			.ConfigureAwait(false);

		// The reload coordinator skips a path the store does not track, so this answers a document closed between the two checks.
		if (!coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot))
			return new DocumentReloadResult(DocumentReloadOutcome.DocumentNotFound, new DocumentRequestIdentity(default, documentUri, 0), null);

		// A canceled publication leaves the views' held-back text out of the store, so the reload would compare the file with older text.
		if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
			return new DocumentReloadResult(DocumentReloadOutcome.Canceled, snapshot.Identity, snapshot);

		DocumentViewCoordinatorDocumentResult<DocumentReloadResult> reload = await coordinator
			.ReloadAsync(new DocumentReloadRequest(snapshot.Identity), cancellationToken)
			.ConfigureAwait(false);

		// A view that holds edits it could not publish, or a conflict, kept the reload from the store, which is no operation of the store in progress.
		if (reload.StoreResult is not { } result)
			return new DocumentReloadResult(DocumentReloadOutcome.BlockedByViews, snapshot.Identity, reload.BlockedSnapshot);

		if (
			reportReloadedAsync is not null
			&& result is { Outcome: DocumentReloadOutcome.Reloaded, Snapshot: { } reloaded }
			&& !string.Equals(snapshot.Content, reloaded.Content, StringComparison.Ordinal)
		)
		{
			await ReportOnDispatcherAsync(dispatcher, () => reportReloadedAsync(snapshot, reloaded, cancellationToken), cancellationToken)
				.ConfigureAwait(false);
		}

		return result;
	}

	// Starts a host's report on the dispatcher and waits for it. The reload or the resolution succeeded and the views follow the file, so a
	// fault of the host's report neither fails the pass nor keeps the files that wait behind this one from reloading.
	private static async Task ReportOnDispatcherAsync(IUiDispatcher dispatcher, Func<Task> reportAsync, CancellationToken cancellationToken)
	{
		await StartOnDispatcherAsync(
				dispatcher,

				async () =>
				{
					try
					{
						await reportAsync().ConfigureAwait(false);
					}
					catch (Exception exception) when (exception is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
					{
						Surface(dispatcher, ExceptionDispatchInfo.Capture(exception));
					}

					return true;
				}
			)
			.ConfigureAwait(false);
	}

	// Rethrows the fault on the dispatcher, where the toolkit's unhandled-exception handler sees it, as the coordinator does for a handler of
	// AttachedDocumentChanged.
	private static void Surface(IUiDispatcher dispatcher, ExceptionDispatchInfo fault)
	{
		try
		{
			dispatcher.Post(fault.Throw);
		}
		catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException)
		{
			// A dispatcher that is shutting down rejects the post, and the reload keeps its result either way.
		}
	}

	private static async Task<DocumentConflictResolutionResult?> ResolveAsync(
		IDocumentViewCoordinator coordinator,
		DocumentReloadResult conflict,
		DocumentConflictResolutionMode? mode,
		CancellationToken cancellationToken
	)
	{
		if (mode is not { } resolution || conflict.Snapshot is not { } snapshot || conflict.ObservedOnDiskStamp is not { } observed)
			return null;

		DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult> resolved = await coordinator
			.ResolveExternalConflictAsync(new DocumentConflictResolutionRequest(snapshot.Identity, observed, resolution), cancellationToken)
			.ConfigureAwait(false);

		return resolved.StoreResult;
	}

	// The hook starts inside the dispatched action, so its code before the first await may touch the UI; its task is awaited off the dispatcher
	// thread, so a prompt that stays open does not hold the dispatcher.
	private static async Task<TResult> StartOnDispatcherAsync<TResult>(IUiDispatcher dispatcher, Func<Task<TResult>> hookAsync)
	{
		Task<TResult>? started = null;

		await dispatcher.InvokeAsync(() => started = hookAsync()).ConfigureAwait(false);

		return await (started ?? throw new InvalidOperationException("The dispatcher completed the call without running the hook.")).ConfigureAwait(
			false
		);
	}
}
