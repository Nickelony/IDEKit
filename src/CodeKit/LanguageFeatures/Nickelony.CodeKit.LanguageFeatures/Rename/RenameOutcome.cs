namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Classifies how a request for the edits of a rename ended.</summary>
/// <remarks>
/// A host that switches over the outcome keeps a default branch, because a later release can add an outcome.
/// </remarks>
public enum RenameOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The provider answered the edits of the rename, and <see cref="RenameResult.Edit"/> holds them.</summary>
	Edited = 1,

	/// <summary>
	/// The provider answered that the rename changes nothing, or answered an edit that it could not use, so there is
	/// no edit to apply.
	/// </summary>
	NothingToChange = 2,

	/// <summary>
	/// The provider refused the request: the new name is blank, or the language server rejected the rename, with the
	/// message it gave when it gave one.
	/// </summary>
	Rejected = 3,

	/// <summary>The provider cannot rename in the document, so a host offers no rename there.</summary>
	Unsupported = 4,

	/// <summary>
	/// The provider got no answer, because the language server did not start, did not answer in time or lost
	/// its connection.
	/// </summary>
	Failed = 5,

	/// <summary>The caller canceled the request.</summary>
	Canceled = 6,

	/// <summary>
	/// The provider answered an edit with file operations that the host did not ask for, so it holds the whole edit
	/// back, and a host that opted in to file operations asks again.
	/// </summary>
	FileOperationsWithheld = 7,
}
