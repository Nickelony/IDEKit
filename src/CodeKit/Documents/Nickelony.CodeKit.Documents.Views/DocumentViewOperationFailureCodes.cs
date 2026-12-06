using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Lists the stable failure codes of the view layer: the coordinator and its views, the file operations of a
/// language-server edit and the undo of one.
/// </summary>
/// <remarks>
/// A <see cref="DocumentOperationFailure.Code"/> on a coordinator result carries one of these values for a failure
/// the coordinator or an attached view, such as <see cref="DocumentTextViewBase"/>, produced, and so does the failure
/// of a file operation of a language-server edit or of the undo of one. Store failures keep the codes listed by
/// <see cref="DocumentOperationFailureCodes"/> and pass through the coordinator unchanged, so each slice owns its
/// vocabulary and a host matches a failure against the list of the slice it called.
/// </remarks>
public static class DocumentViewOperationFailureCodes
{
	/// <summary>
	/// Opening a document failed: the view did not accept the attachment, a view member threw, the open raised
	/// an unexpected exception, or the store stopped tracking the document.
	/// </summary>
	/// <remarks>
	/// A view member counts when it threw while the open path consulted it, and the store counts when it stopped
	/// tracking the document before the view attached.
	/// </remarks>
	public const string OpenFailed = "OpenFailed";

	/// <summary>A view could not refresh from document content.</summary>
	public const string ViewRefreshFailed = "ViewRefreshFailed";

	/// <summary>A view could not acknowledge an applied mutation.</summary>
	public const string ViewAcknowledgeFailed = "ViewAcknowledgeFailed";

	/// <summary>
	/// A replacement published through <see cref="IDocumentView.ApplyRequested"/> could not be applied to the document.
	/// </summary>
	public const string ViewApplyFailed = "ViewApplyFailed";

	/// <summary>A view threw while it was asked to publish its pending edits.</summary>
	public const string ViewPublishFailed = "ViewPublishFailed";

	/// <summary>A view threw when it was closed because its document was removed.</summary>
	public const string ViewCloseFailed = "ViewCloseFailed";

	/// <summary>
	/// The dispatcher of a view refused a call of the coordinator, as a closed window's dispatcher does, so the view
	/// is reported as failed.
	/// </summary>
	/// <remarks>
	/// The view was not reached. The host detaches a view before its dispatcher shuts down.
	/// </remarks>
	public const string ViewDispatcherUnavailable = "ViewDispatcherUnavailable";

	/// <summary>A view could not apply a document identity change.</summary>
	public const string ViewIdentityUpdateFailed = "ViewIdentityUpdateFailed";

	/// <summary>
	/// A view threw while its pending-edit and conflict state was probed to decide whether it blocks a store operation.
	/// </summary>
	public const string ViewStateProbeFailed = "ViewStateProbeFailed";

	/// <summary>
	/// A view of the document held pending edits or a conflict when a language-server edit or a draft restore
	/// reached it, so the edit or the draft was not applied over them.
	/// </summary>
	public const string ViewHoldsPendingEdits = "ViewHoldsPendingEdits";

	/// <summary>A view could not acquire or release the delete lease of a delete or folder move.</summary>
	public const string DeleteLeaseFailed = "DeleteLeaseFailed";

	/// <summary>
	/// The target of a file operation of a language-server edit exists, and the operation allows neither overwriting
	/// nor skipping it.
	/// </summary>
	public const string ResourceExists = "ResourceExists";

	/// <summary>
	/// The target of a file operation of a language-server edit is missing, and the operation does not allow
	/// skipping it.
	/// </summary>
	public const string ResourceNotFound = "ResourceNotFound";

	/// <summary>
	/// The target of a file operation of a language-server edit is a folder, which the operation cannot act
	/// on as asked.
	/// </summary>
	public const string ResourceIsFolder = "ResourceIsFolder";

	/// <summary>
	/// The target of a file operation of a language-server edit is no local file or folder, so there is nothing on disk
	/// to change.
	/// </summary>
	public const string ResourceNotLocal = "ResourceNotLocal";

	/// <summary>
	/// An undo of a workspace edit could not take back one of its changes, and the message names the file.
	/// </summary>
	public const string UndoFailed = "UndoFailed";
}
