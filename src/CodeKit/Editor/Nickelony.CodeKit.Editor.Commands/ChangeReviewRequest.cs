namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>A change that an agent proposes, for the host to show to the person.</summary>
/// <param name="Title">What the change does, in a sentence for the title of the review.</param>
/// <param name="Documents">
/// The documents the change would alter, each with the text it would have; every one differs from the current text.
/// </param>
public sealed record ChangeReviewRequest(string Title, IReadOnlyList<ProposedDocument> Documents);
