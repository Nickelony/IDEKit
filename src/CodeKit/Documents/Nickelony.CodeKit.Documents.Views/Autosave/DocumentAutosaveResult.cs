using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>Contains the documents that a save of every unsaved document wrote and the ones it did not.</summary>
/// <param name="Saved">The documents that were written, each as the snapshot the save left.</param>
/// <param name="NotSaved">
/// The documents with unsaved changes that the save did not write: an untitled document, which has no file;
/// a document whose file changed on disk since the document was read; a document whose view held back its text;
/// and a document whose write failed. The host reads each snapshot to tell which, and a close that must lose
/// nothing waits for this list to be empty.
/// </param>
public sealed record DocumentAutosaveResult(IReadOnlyList<DocumentSnapshot> Saved, IReadOnlyList<DocumentUri> NotSaved);
