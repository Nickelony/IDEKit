namespace Nickelony.CodeKit.Documents.Views.Autosave;

/// <summary>Contains the documents that a save of every unsaved document wrote and the ones it did not.</summary>
/// <param name="Saved">The documents that were written, each as the snapshot the save left.</param>
/// <param name="NotSaved">
/// The documents with unsaved changes that the save did not write, each with the reason: an untitled document, a view
/// that held back its text, or a store that did not write it, such as a file that changed on disk or a failed write.
/// A close that must lose nothing waits for this list to be empty.
/// </param>
public sealed record DocumentAutosaveResult(IReadOnlyList<DocumentSnapshot> Saved, IReadOnlyList<DocumentAutosaveSkip> NotSaved);
