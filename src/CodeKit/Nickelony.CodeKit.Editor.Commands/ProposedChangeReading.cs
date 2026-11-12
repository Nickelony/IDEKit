namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the command that proposes a change answers once the person closed the review.</summary>
/// <param name="Files">What the person decided for each document.</param>
/// <param name="Resolved">Whether the person decided every hunk, and not only closed the review.</param>
/// <param name="Message">A sentence that says what happened, for a caller that reads no counts.</param>
internal sealed record ProposedChangeReading(IReadOnlyList<ReviewedDocumentReading> Files, bool Resolved, string Message);
