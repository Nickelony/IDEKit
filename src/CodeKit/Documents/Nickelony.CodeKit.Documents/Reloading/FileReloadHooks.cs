using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Reloading;

/// <summary>Supplies the asynchronous hooks of a <see cref="FileReloadCoordinator{TDecision}"/>.</summary>
/// <typeparam name="TDecision">
/// The host-neutral value produced by <see cref="DecideConflictAsync"/> and passed back to
/// <see cref="ResolveConflictAsync"/>; one hooks value serves one decision type.
/// </typeparam>
/// <remarks>
/// A hook added later is an optional init-only property, never a <see langword="required"/> one, so an initializer
/// compiled against these hooks still builds. A host that only needs to observe a resolution or a fault sets the hook
/// that reports it and does not wrap the others.
/// </remarks>
public sealed class FileReloadHooks<TDecision>
{
	/// <summary>Reloads a tracked document and returns its result.</summary>
	/// <remarks>
	/// It runs on the thread that started the pass until the pass has to wait for a hook that has not completed,
	/// and on the thread that completes that hook after that, usually a thread-pool thread, so it reaches a UI member
	/// only through a dispatcher.
	/// </remarks>
	public required Func<string, CancellationToken, Task<DocumentReloadResult>> ReloadDocumentAsync { get; init; }

	/// <summary>Asks the host how to resolve the conflict of a document, interactively or procedurally.</summary>
	/// <remarks>
	/// <para>
	/// The argument carries the conflict outcome, the current snapshot, and the requested identity.
	/// </para>
	/// <para>
	/// The coordinator passes the decision through unread, so what a <see langword="default"/> or
	/// <see langword="null"/> decision means is the convention of <see cref="ResolveConflictAsync"/>; the hooks of
	/// <c>DocumentViewReloadHooksFactory</c> read a <see langword="null"/> decision as keeping the conflict.
	/// </para>
	/// <para>
	/// Required when <see cref="ResolveConflictAsync"/> is supplied, because the resolver receives only the decision
	/// this callback returns.
	/// </para>
	/// <para>
	/// It runs where <see cref="ReloadDocumentAsync"/> runs, so a callback that shows
	/// a dialog moves to the UI thread itself; the hooks that <c>DocumentViewReloadHooksFactory.Create</c> returns
	/// do so through the dispatcher.
	/// </para>
	/// </remarks>
	public Func<DocumentReloadResult, CancellationToken, Task<TDecision>>? DecideConflictAsync { get; init; }

	/// <summary>
	/// Resolves an external file conflict with the host decision, or <see langword="null"/> to report conflicts
	/// without prompting.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It runs where <see cref="ReloadDocumentAsync"/> runs. The answer decides one of three cases:
	/// the property is <see langword="null"/>, so nothing prompts and the conflict goes to
	/// <see cref="ReportReloadFailureAsync"/>; the delegate returns <see langword="null"/> or an outcome other than
	/// <see cref="DocumentConflictResolutionOutcome.ResolvedWithDisk"/> or
	/// <see cref="DocumentConflictResolutionOutcome.ResolvedWithLogical"/>, which is reported as the original conflict;
	/// and a resolved outcome, which resolves the conflict and reports nothing.
	/// </para>
	/// </remarks>
	public Func<DocumentReloadResult, TDecision, CancellationToken, Task<DocumentConflictResolutionResult?>>? ResolveConflictAsync { get; init; }

	/// <summary>Reports a failed reload result, or <see langword="null"/> to report nothing.</summary>
	/// <remarks>
	/// <para>
	/// It is not called
	/// for a <see cref="DocumentReloadOutcome.Reloaded"/>, <see cref="DocumentReloadOutcome.Unchanged"/>,
	/// <see cref="DocumentReloadOutcome.FileMissing"/> or <see cref="DocumentReloadOutcome.Canceled"/> result,
	/// nor for an external conflict that the resolver resolved. A failed resolution is reported
	/// as the original conflict result, and a conflict without a resolver is reported without prompting.
	/// </para>
	/// <para>
	/// It runs where <see cref="ReloadDocumentAsync"/> runs.
	/// </para>
	/// </remarks>
	public Func<DocumentReloadResult, CancellationToken, Task>? ReportReloadFailureAsync { get; init; }

	/// <summary>
	/// Observes each answer of <see cref="ResolveConflictAsync"/> that is not <see langword="null"/>, or
	/// <see langword="null"/> to observe none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It receives the resolution whatever its outcome, so a host that moves a change-marker baseline when the conflict
	/// resolved checks <see cref="DocumentConflictResolutionResult.Outcome"/> itself. An unresolved one is still
	/// reported to <see cref="ReportReloadFailureAsync"/> as the original conflict.
	/// </para>
	/// <para>
	/// It runs where <see cref="ReloadDocumentAsync"/> runs, after the resolver returned, so a host does not wrap the
	/// resolver to see its answer.
	/// </para>
	/// </remarks>
	public Func<DocumentConflictResolutionResult, CancellationToken, Task>? ReportResolutionAsync { get; init; }

	/// <summary>
	/// Reports the exception that faulted a pass started by
	/// <see cref="FileReloadCoordinator{TDecision}.StartProcessingQueuedFilesAsync"/>, or <see langword="null"/> to
	/// report nothing.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It is called only for a pass that <see cref="FileReloadCoordinator{TDecision}.StartProcessingQueuedFilesAsync"/>
	/// started, and not for one that ends by cancellation; the caller of a pass that
	/// <see cref="FileReloadCoordinator{TDecision}.ProcessQueuedFilesAsync"/> started receives the exception itself.
	/// The files that the pass had not reloaded stay queued either way.
	/// </para>
	/// <para>
	/// It runs on a thread-pool thread, or on the caller's thread when the pass faulted before it first waited, so it
	/// reaches a UI member only through a dispatcher. It runs after the pass ended, so it may run while a later pass
	/// and that pass's own fault report run; the coordinator does not serialize it. A report that starts a pass does
	/// not await it. An exception that it throws is contained, because nothing is left to receive it.
	/// </para>
	/// </remarks>
	public Func<Exception, CancellationToken, Task>? ReportPassFaultAsync { get; init; }
}
