namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>Holds the open and file-change choices of a <see cref="DocumentDraftRestorer"/>.</summary>
public sealed record DocumentDraftRestorerOptions
{
	/// <summary>The options that restore only over the file of the draft, and open with the defaults.</summary>
	public static DocumentDraftRestorerOptions Default { get; } = new();

	/// <summary>
	/// The options that open a document the store does not track yet; <see langword="null"/> (the default) opens
	/// with <see cref="DocumentOpenOptions.Default"/>.
	/// </summary>
	/// <remarks>
	/// The restore sets <see cref="DocumentOpenOptions.CreateIfMissing"/> itself: a draft typed over a file opens only
	/// a file that exists, and a draft typed over a path with no file opens the new document.
	/// </remarks>
	public DocumentOpenOptions? OpenOptions { get; init; }

	/// <summary>
	/// Whether the restore puts the draft over a file that changed since the draft was typed;
	/// <see langword="false"/> by default, which leaves the document alone and reports
	/// <see cref="DocumentDraftRestoreOutcome.FileChanged"/>.
	/// </summary>
	/// <remarks>
	/// A restore over a changed file still opens the file, replaces the text in the store and writes nothing, and it
	/// keeps every other check: a document with unsaved changes, a view that holds edits and a document that already
	/// holds the draft are reported as without this option. It reports
	/// <see cref="DocumentDraftRestoreOutcome.RestoredOverChangedFile"/> instead of
	/// <see cref="DocumentDraftRestoreOutcome.Restored"/>, so a host that asks the user first can say that a later save
	/// overwrites the other change.
	/// </remarks>
	public bool RestoreOverChangedFile { get; init; }
}
