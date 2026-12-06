using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Drafts;

/// <summary>Contains the drafts that a store found, oldest first, and the draft files that it could not read.</summary>
/// <param name="Drafts">The drafts that were read.</param>
/// <param name="UnreadableFilePaths">
/// The draft files that did not parse or that name an encoding the process cannot resolve; the store leaves
/// them in place, so the host reports them and decides.
/// </param>
public sealed record DocumentDraftReadResult(IReadOnlyList<DocumentDraft> Drafts, IReadOnlyList<string> UnreadableFilePaths)
{
	/// <summary>
	/// Explains a folder that could not be listed, with <see cref="DocumentOperationFailureCodes.AccessDenied"/> for a
	/// permission failure or <see cref="DocumentOperationFailureCodes.ReadFailed"/> for another I/O failure, and then
	/// <see cref="Drafts"/> holds the drafts that were read before the listing failed; <see langword="null"/> when the
	/// folder was read to its end.
	/// </summary>
	public DocumentOperationFailure? Failure { get; init; }
}
