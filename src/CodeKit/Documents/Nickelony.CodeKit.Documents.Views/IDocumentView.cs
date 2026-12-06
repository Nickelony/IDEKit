using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Represents a view of a document, such as a text view, a preview, or another document model.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The coordinator adds the <see cref="ApplyRequested"/> subscription on the thread
/// that resumes the attach, and event accessors must still be usable from any thread. Members must tolerate reentrant
/// calls from <see cref="ApplyRequested"/>, because an inline dispatcher runs the apply pipeline synchronously
/// inside a raise.
/// </description>
/// </item>
/// <item>
/// <description>
/// Lifecycle: the coordinator attaches the view with <see cref="OpenAsync"/>, and a view may receive
/// <see cref="CloseAsync"/> after a rejected attach, so closing must be safe for a view that never attached.
/// </description>
/// </item>
/// <item>
/// <description>
/// While attached, the view receives <see cref="RefreshAsync"/>
/// for unseen content or version updates, <see cref="AcknowledgeIdentityAsync"/> after an identity change,
/// and <see cref="AcknowledgeApplyAsync"/> when a mutation published by the view or a coordinator-initiated discard
/// becomes the document state.
/// </description>
/// </item>
/// <item>
/// <description>
/// Delete operations and folder moves ask views that implement <see cref="IDocumentDeleteLeaseView"/> to acquire
/// and always release a delete lease.
/// </description>
/// </item>
/// <item>
/// <description>
/// A call returns a task so that a view whose editor applies a snapshot asynchronously need not block.
/// The token of a call is canceled when the caller of the operation cancels its own token, where the operation
/// can be canceled, and when the coordinator stops. A call that must finish a change the store has already made
/// receives the stop alone, because a view that abandoned it would diverge from the document. A view that waits
/// on anything outside the call, such as a remote editor, passes the token on and ends the call when it is canceled,
/// by throwing <see cref="OperationCanceledException"/> for that token. The outcome enums of the calls have no
/// canceled member. The coordinator reports a call that ended with an <see cref="OperationCanceledException"/>
/// while the token of the call is canceled as an issue of kind
/// <see cref="Coordination.DocumentViewSynchronizationIssueKind.Failed"/> whose failure has the code
/// <see cref="Failures.DocumentOperationFailureCodes.Canceled"/> and keeps the exception, which is no fault of the
/// view. A lease acquisition that the stop canceled before the store was reached ends the delete, the folder delete
/// or the folder rename with its own canceled outcome instead, after the leases are rolled back. An attach reports
/// <see cref="Coordination.DocumentViewCoordinatorOpenOutcome.Canceled"/>. An <see cref="OperationCanceledException"/>
/// while the token of the call is not canceled is a failure of the view. <see cref="CloseAsync"/> and
/// <see cref="IDocumentDeleteLeaseView.ReleaseDeleteLeaseAsync"/> still run to their end when their token is canceled,
/// so one that ends with the cancellation reports the same code, because the code names what ended the call.
/// </description>
/// </item>
/// <item>
/// <description>
/// The coordinator starts the call on the thread of its dispatcher, or on the dispatcher of a view
/// that implements <see cref="IDocumentDispatcherView"/>, and awaits the task without blocking. A view that finishes
/// inside the call returns a completed task, and the coordinator then treats the call as a synchronous one.
/// </description>
/// </item>
/// <item>
/// <description>
/// The coordinator
/// does not serialize the calls to one view. When operations overlap, it can start a call before an earlier
/// call of that view completed, so a view that completes later orders its own calls and ignores a snapshot
/// older than the one it holds, which a refresh reports as <see cref="DocumentViewRefreshOutcome.Refreshed"/>. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#views-that-complete-later">document views lifecycle guide</see>
/// states what the coordinator keeps closed while a call is pending.
/// </description>
/// </item>
/// <item>
/// <description>
/// A view
/// with <see cref="HasPendingEdits"/> or <see cref="HasConflict"/> blocks the operations that could lose that state,
/// and the operations that only change the document identity do not block on view state. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#blocking-policy">blocking policy</see>
/// of the document views guide lists each operation.
/// </description>
/// </item>
/// </list>
/// <para>
/// A capability added after 1.0 arrives as a sibling interface that the coordinator reads with a type test, as it reads
/// <see cref="IDocumentPublishingView"/>, so a view that lacks it stays valid.
/// </para>
/// </remarks>
public interface IDocumentView
{
	/// <summary>Raised when the view requests that edited content be published to the document.</summary>
	/// <remarks>
	/// Raise the event with the view instance as the sender and on the thread of the view; the coordinator identifies
	/// the publishing view from it. The event request must identify the view's current document key, URI, and version.
	/// The raise has no synchronous completion channel: the coordinator applies the replacement
	/// and acknowledges the outcome through <see cref="AcknowledgeApplyAsync"/>, with the current state when the store
	/// rejects the replacement. A failure thrown by the apply path itself is recorded as unsynchronized view state,
	/// reported with <c>DocumentViewOperationFailureCodes.ViewApplyFailed</c> and the exception detail,
	/// and blocks the operations that destroy the document until a successful refresh clears it. A raise from a view
	/// that DetachView has removed is ignored.
	/// </remarks>
	event EventHandler<ApplyRequestedEventArgs> ApplyRequested;

	/// <summary>
	/// The stable identifier for reporting and distinguishing this view; a blank or whitespace id cannot be attached,
	/// and the value must not change while the view is registered.
	/// </summary>
	string ViewId { get; }

	/// <summary>The current logical document identity, or <see langword="null"/> when the view shows none.</summary>
	DocumentKey? DocumentKey { get; }

	/// <summary>Whether the view has edits that are not published to the document.</summary>
	bool HasPendingEdits { get; }

	/// <summary>Whether the view cannot currently be synchronized without conflict resolution.</summary>
	bool HasConflict { get; }

	/// <summary>Attaches the view to a document snapshot and makes that snapshot its current content.</summary>
	/// <param name="snapshot">The document snapshot to attach.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the open, which is canceled when the caller of the attach cancels its token
	/// and when the coordinator stops.
	/// </param>
	/// <returns>
	/// An open outcome; return <see cref="DocumentViewOpenOutcome.AlreadyOpen"/> when the view is already attached.
	/// </returns>
	ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default);

	/// <summary>Refreshes the view from a document snapshot.</summary>
	/// <param name="snapshot">The document snapshot to refresh from.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the refresh, which the coordinator cancels when it stops.
	/// </param>
	/// <remarks>
	/// The view may return <see cref="DocumentViewRefreshOutcome.MarkedStale"/> when it cannot apply
	/// the snapshot immediately.
	/// </remarks>
	ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default);

	/// <summary>Applies a document identity change, such as a rename or folder move, to the view.</summary>
	/// <param name="change">The identity change to apply.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the acknowledgment, which the coordinator cancels when it stops.
	/// </param>
	/// <remarks>
	/// The view should update its document URI
	/// and content from <see cref="DocumentViewIdentityChange.Snapshot"/> before reporting success. A successful result
	/// also clears the coordinator's unsynchronized state for the view. A rename keeps the document key,
	/// so a view that shows a document other than <see cref="DocumentViewIdentityChange.OldDocumentKey"/> must report
	/// <see cref="DocumentViewIdentityOutcome.Failed"/> instead of adopting the snapshot.
	/// </remarks>
	ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(DocumentViewIdentityChange change, CancellationToken cancellationToken = default);

	/// <summary>Acknowledges the result of applying a logical document mutation to the view.</summary>
	/// <param name="result">The mutation result the view should adopt.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the acknowledgment, which the coordinator cancels when it stops.
	/// </param>
	/// <remarks>
	/// Used when a mutation published by the view, or a coordinator-initiated discard, becomes the document state.
	/// A non-applied acknowledgment leaves the view unsynchronized.
	/// </remarks>
	ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default);

	/// <summary>Releases the document the view shows, so it shows none afterwards.</summary>
	/// <param name="cancellationToken">
	/// A token that the coordinator cancels when it stops, and no caller token cancels, because a close
	/// must run to its end. A view that observes the cancellation releases what it holds without waiting
	/// for anything that can be skipped, and still completes.
	/// </param>
	/// <remarks>
	/// <para>
	/// Closing a view does not remove it from the coordinator. The owner calls
	/// <c>IDocumentViewCoordinator.DetachView</c> and this member, in either order, and then disposes the view; the
	/// coordinator does both itself for a view of a document that a delete removes.
	/// </para>
	/// <para>
	/// Closing must be idempotent: a file or folder delete closes the views it captured even when the owner
	/// already detached them, and the owner may have closed a view itself, so an implementation must tolerate a repeat
	/// close without faulting or double-releasing resources.
	/// </para>
	/// </remarks>
	ValueTask CloseAsync(CancellationToken cancellationToken = default);
}
