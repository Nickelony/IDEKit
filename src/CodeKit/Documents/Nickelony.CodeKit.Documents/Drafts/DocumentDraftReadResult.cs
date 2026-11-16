namespace Nickelony.CodeKit.Documents.Drafts;

/// <summary>Contains the drafts that a store found, oldest first, and the draft files that it could not read.</summary>
/// <param name="Drafts">The drafts that were read.</param>
/// <param name="UnreadableFilePaths">
/// The draft files that did not parse or that name an encoding the process cannot resolve; the store leaves
/// them in place, so the host reports them and decides.
/// </param>
public sealed record DocumentDraftReadResult(IReadOnlyList<DocumentDraft> Drafts, IReadOnlyList<string> UnreadableFilePaths);
