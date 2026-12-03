using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Reloading;

/// <summary>Supplies the asynchronous hooks of a <see cref="FileReloadCoordinator{TDecision}"/>.</summary>
/// <typeparam name="TDecision">
/// The host-neutral value produced by <see cref="DecideConflictAsync"/> and passed back to
/// <see cref="ResolveConflictAsync"/>; one hooks value serves one decision type.
/// </typeparam>
/// <remarks>
/// A hook added later is an optional init-only property, never a <see langword="required"/> one, so an initializer
/// compiled against these hooks still builds.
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

	/// <summary>Asks the host for a reload decision on a conflicted document, interactively or procedurally.</summary>
	/// <remarks>
	/// <para>
	/// The argument carries the conflict outcome, the current snapshot, and the requested identity.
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
	/// It runs where <see cref="ReloadDocumentAsync"/> runs.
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
}
