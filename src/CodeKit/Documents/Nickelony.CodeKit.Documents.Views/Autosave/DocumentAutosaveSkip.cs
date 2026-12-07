using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>Names a document with unsaved changes that a save of every unsaved document did not write, and why.</summary>
/// <param name="DocumentUri">The document that was not written.</param>
/// <param name="Kind">Why the document was not written.</param>
/// <param name="SaveResult">
/// The result of the save that failed, for <see cref="DocumentAutosaveSkipKind.SaveFailed"/>; otherwise,
/// <see langword="null"/>.
/// </param>
/// <remarks>
/// A canceled publication or save throws <see cref="OperationCanceledException"/> from the save instead of
/// listing the document.
/// </remarks>
public sealed record DocumentAutosaveSkip(DocumentUri DocumentUri, DocumentAutosaveSkipKind Kind, DocumentSaveResult? SaveResult = null);

/// <summary>Says why a save of every unsaved document did not write a document.</summary>
/// <remarks>
/// The enum can grow as the autosaver learns to tell another reason apart, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum DocumentAutosaveSkipKind
{
	/// <summary>No kind was recorded; no skip carries it.</summary>
	Unknown = 0,

	/// <summary>The document has no file, as an untitled document has none, so the autosaver does not write it.</summary>
	Untitled = 1,

	/// <summary>
	/// A view of the document holds edits it did not publish, a conflict, or a failed synchronization, so the store
	/// may not hold the text the user sees.
	/// </summary>
	/// <remarks>
	/// Also the kind of a save that a view blocked before it reached the store. The host reads the views of the document
	/// through <see cref="IDocumentViewCoordinator.GetAttachedViews"/>.
	/// </remarks>
	HeldByView = 2,

	/// <summary>The store did not write the document; <see cref="DocumentAutosaveSkip.SaveResult"/> says why.</summary>
	/// <remarks>
	/// The outcome of the result tells a file that changed on disk from a busy document, a failed write and a write whose
	/// final state is unknown.
	/// </remarks>
	SaveFailed = 3,
}
