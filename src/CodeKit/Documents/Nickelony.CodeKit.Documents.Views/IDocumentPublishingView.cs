namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Represents a document view that holds edits back, for example until typing pauses,
/// and publishes them when the coordinator asks.
/// </summary>
/// <remarks>
/// <see cref="Coordination.IDocumentViewCoordinator.PublishPendingEditsAsync"/> asks every attached view of a document
/// that implements this interface before an operation that must see the text the user sees, such as a save, a reload,
/// or an edit of a language server. A view that implements only <see cref="IDocumentView"/> keeps its pending edits,
/// and the coordinator reports it as a view that blocks.
/// Members added after 1.0 arrive as default interface members, so a view that the host wrote keeps compiling.
/// </remarks>
public interface IDocumentPublishingView : IDocumentView
{
	/// <summary>Raised after the user changed the text of a view that holds its edits back.</summary>
	/// <remarks>
	/// The coordinator reports it as <see cref="Coordination.AttachedDocumentChangeKind.Edited"/>,
	/// because neither a publication nor a change of the store announces the edit, so the idle autosave
	/// and the draft write of a host arm on it. Raise it with the view instance as the sender and on the thread
	/// of the view, also when the change returned the text to the last snapshot. A view that publishes each change
	/// raises <see cref="IDocumentView.ApplyRequested"/> instead, and the text of a snapshot that the view adopts
	/// is no edit. The undo history notes at the raise who typed, so raise it in the flow of the edit. Typing of several
	/// people that one publication holds belongs to the last of them.
	/// </remarks>
	event EventHandler? Edited;

	/// <summary>
	/// Raises <see cref="IDocumentView.ApplyRequested"/> now with the pending edits, or does nothing when the view
	/// holds none.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the publication.</param>
	/// <remarks>
	/// The coordinator calls it on the view's thread,
	/// and the raise must happen before the returned task completes, or inside the acknowledgment
	/// of a publication still in flight, which the coordinator waits for. A view that cancels
	/// with the token throws <see cref="OperationCanceledException"/>, and the coordinator then reports the publication
	/// as canceled.
	/// </remarks>
	ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default);
}
