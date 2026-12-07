using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Contains the result of opening a document and attaching a view.</summary>
/// <param name="Outcome">The open-and-attach outcome.</param>
/// <param name="Snapshot">
/// The snapshot the view opened on, which is newer than the loaded
/// one when a replacement reached the store before the view attached, or the current snapshot of the document the view
/// is attached to; otherwise, <see langword="null"/>.
/// </param>
/// <param name="Failure">Explains a load or attachment failure, when one occurred.</param>
/// <param name="StoreResult">
/// The store outcome the open path reached; <see langword="null"/> when no store call happened.
/// </param>
/// <remarks>
/// <para>
/// <see cref="Snapshot"/> is <see langword="null"/> in these cases:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// No document was loaded: the path is invalid, missing or a folder, or the load failed or was canceled.
/// </description>
/// </item>
/// <item><description>The view was unavailable, or its id was already claimed before the load.</description></item>
/// <item>
/// <description>
/// An unexpected exception interrupted the open or attach, or the store stopped tracking the document
/// before the view attached. Both are reported as <see cref="DocumentViewCoordinatorOpenOutcome.OpenFailed"/>.
/// </description>
/// </item>
/// </list>
/// <para>
/// A no-op open of an already-registered view carries the snapshot of the document the view
/// is attached to, or <see langword="null"/> when that document is not tracked.
/// </para>
/// <para>
/// <see cref="StoreResult"/> lets a host tell a fresh load from a document that was already open
/// and merely received the view, and it is <see langword="null"/> when the view validation answered first.
/// <see cref="Outcome"/> uses the coordinator vocabulary and can differ from the store outcome: a view attached
/// to an already-open document reports <see cref="DocumentViewCoordinatorOpenOutcome.Opened"/> while the store
/// reported <see cref="DocumentOpenOutcome.AlreadyOpen"/>.
/// </para>
/// </remarks>
public sealed record DocumentViewCoordinatorOpenResult(
	DocumentViewCoordinatorOpenOutcome Outcome,
	DocumentSnapshot? Snapshot,
	DocumentOperationFailure? Failure = null,
	DocumentOpenResult? StoreResult = null
)
{
	/// <summary>
	/// Whether the document is open after the call: the outcome is <see cref="DocumentViewCoordinatorOpenOutcome.Opened"/>
	/// or <see cref="DocumentViewCoordinatorOpenOutcome.AlreadyOpen"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="Snapshot"/> can still be <see langword="null"/> for an <see cref="DocumentViewCoordinatorOpenOutcome.AlreadyOpen"/>
	/// of a registered view whose document is not tracked, so a host that reads the snapshot checks it too.
	/// </remarks>
	public bool Succeeded => Outcome is DocumentViewCoordinatorOpenOutcome.Opened or DocumentViewCoordinatorOpenOutcome.AlreadyOpen;
}

/// <summary>Describes the outcome of a coordinator open operation, with or without view attachment.</summary>
/// <remarks>
/// The enum can grow as the coordinator learns another way for an open to end, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum DocumentViewCoordinatorOpenOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The document was opened, or it was already open and the supplied view was attached.</summary>
	Opened = 1,

	/// <summary>The document was already open and the call was a no-op.</summary>
	/// <remarks>
	/// Produced when no view was supplied and the store reports the document already open, when the supplied
	/// view was already registered, or when a concurrent <see cref="IDocumentViewCoordinator.DetachView"/>
	/// removed the view mid-attach. A registered view result carries the current snapshot,
	/// or <see langword="null"/> when that document is not tracked.
	/// </remarks>
	AlreadyOpen = 2,

	/// <summary>
	/// The supplied view has a document, pending edits, a conflict, or could not report its id or state,
	/// so it cannot be attached to another document.
	/// </summary>
	/// <remarks>
	/// <see cref="DocumentViewCoordinatorOpenResult.Failure"/> carries the detail when a view member threw.
	/// </remarks>
	ViewUnavailable = 3,

	/// <summary>The supplied view could not be attached because it is already in use.</summary>
	/// <remarks>
	/// A different registered view reports the same view id, or the view itself reported that it is attached elsewhere.
	/// The loaded snapshot is carried when the conflict was detected after the document was loaded; the supplied view
	/// is detached again for a duplicate id and stays untouched when its own attach reported the conflict.
	/// </remarks>
	ViewInUse = 4,

	/// <summary>
	/// The document was loaded but the view did not accept the attachment;
	/// <see cref="DocumentViewCoordinatorOpenResult.Failure"/> carries the detail.
	/// </summary>
	ViewRejected = 5,

	/// <summary>The path is <see langword="null"/>, blank, relative, or cannot be normalized.</summary>
	InvalidPath = 6,

	/// <summary>
	/// The path does not exist and the open options did not allow creating a new document, or the store tracks
	/// no document for the URI that <see cref="IDocumentViewCoordinator.AttachViewAsync"/> was given.
	/// </summary>
	/// <remarks>
	/// The open options do not allow a new document when <see cref="DocumentOpenOptions.CreateIfMissing"/>
	/// is <see langword="false"/>.
	/// </remarks>
	NotFound = 7,

	/// <summary>The path exists as a folder, not a file.</summary>
	/// <remarks>
	/// A folder cannot be tracked as a document, so the open is rejected: nothing is loaded
	/// and <see cref="DocumentViewCoordinatorOpenResult.Snapshot"/> is <see langword="null"/>.
	/// </remarks>
	IsDirectory = 8,

	/// <summary>The load failed, and <see cref="DocumentViewCoordinatorOpenResult.Failure"/> says why.</summary>
	LoadFailed = 9,

	/// <summary>
	/// Opening the document and attaching
	/// the view threw an unexpected exception, or the store stopped tracking the document before the view attached;
	/// <see cref="DocumentViewCoordinatorOpenResult.Failure"/> carries the detail.
	/// </summary>
	/// <remarks>
	/// <see cref="IDocumentViewCoordinator.OpenWithViewAsync"/>,
	/// <see cref="IDocumentViewCoordinator.CreateUntitledWithViewAsync"/>, and
	/// <see cref="IDocumentViewCoordinator.AttachViewAsync"/> produce this outcome,
	/// and <see cref="IDocumentViewCoordinator.OpenAsync"/> never does: it lets an unexpected store
	/// exception fault its task, and missing options are argument errors that throw instead. A document that this call
	/// loaded and that a close, a delete or a move removed between the store open and the attach leaves the view
	/// unopened and unregistered, and a new open of the path loads the document again.
	/// </remarks>
	OpenFailed = 10,

	/// <summary>
	/// The caller canceled the token before the view attached: during the load, or while the view's open
	/// or another attach of the same view had not completed.
	/// </summary>
	/// <remarks>
	/// A view that ends its open because the coordinator began to stop reports it too. A view whose own open
	/// had not completed receives <see cref="IDocumentView.CloseAsync"/> at once, so it closes a document
	/// it adopts afterwards. A document the call loaded is closed again, because no view shows it.
	/// </remarks>
	Canceled = 11,
}
