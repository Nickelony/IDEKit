using Nickelony.CodeKit.Documents.Reloading;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// The optional callbacks of a host that the hooks of <see cref="DocumentViewReloadHooksFactory"/> call
/// to report a reload, a conflict resolution and a faulted pass.
/// </summary>
/// <remarks>
/// Every callback starts on the dispatcher thread that the factory was given,
/// so each may show a dialog or touch a view. A hook added later is an optional init-only property,
/// never a <see langword="required"/> one, so an initializer compiled against these hooks still builds,
/// as it does for <see cref="FileReloadHooks{TDecision}"/>.
/// </remarks>
public sealed class DocumentViewReloadReportHooks
{
	/// <summary>
	/// Receives a reload that failed and a conflict that stayed, or <see langword="null"/> to report nothing.
	/// </summary>
	/// <remarks>
	/// It starts on the dispatcher thread.
	/// </remarks>
	public Func<DocumentReloadResult, CancellationToken, Task>? ReportReloadFailureAsync { get; init; }

	/// <summary>
	/// Receives a reload that replaced the text of a document, with the snapshot
	/// before and the snapshot after, or <see langword="null"/> to report nothing.
	/// </summary>
	/// <remarks>
	/// It starts on the dispatcher thread once every view follows the file,
	/// and the reload pass waits for it. A fault of the callback does not fail the pass, because the hooks
	/// post it to the dispatcher, where the toolkit's unhandled-exception handler sees it. A host observes
	/// a reload through it, for example to move a change-marker baseline, instead of wrapping the hooks.
	/// </remarks>
	public Func<DocumentSnapshot, DocumentSnapshot, CancellationToken, Task>? ReportReloadedAsync { get; init; }

	/// <summary>
	/// Receives the result of each conflict resolution that the coordinator answered, whatever its outcome,
	/// or <see langword="null"/> to observe none.
	/// </summary>
	/// <remarks>
	/// It starts on the dispatcher thread after every view follows the resolution, and the reload
	/// pass waits for it. A fault of the callback does not fail the pass, because the hooks post it to the dispatcher,
	/// as they do for <see cref="ReportReloadedAsync"/>. A host observes a resolution through it, for example to move
	/// a change-marker baseline, instead of wrapping the hooks.
	/// </remarks>
	public Func<DocumentConflictResolutionResult, CancellationToken, Task>? ReportResolutionAsync { get; init; }

	/// <summary>
	/// Receives the exception
	/// that faulted a pass started by <see cref="FileReloadCoordinator{TDecision}.StartOrJoinObservedPassAsync"/>,
	/// or <see langword="null"/> to report nothing.
	/// </summary>
	/// <remarks>
	/// It starts on the dispatcher thread, so it may show a message; it is not serialized, so it may run
	/// while the report of another pass is still open. An exception that it throws is dropped.
	/// </remarks>
	public Func<Exception, CancellationToken, Task>? ReportPassFaultAsync { get; init; }
}
