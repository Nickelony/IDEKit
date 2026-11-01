namespace Nickelony.CodeKit.Text.Editing;

/// <summary>Describes one conflict between two edits of a batch.</summary>
/// <param name="Kind">The rule that the batch violates.</param>
/// <param name="EditIndex">The index of the edit that triggered the conflict.</param>
/// <param name="RelatedEditIndex">The index of the edit it conflicts with.</param>
internal readonly record struct TextEditConflict(TextEditPreparationIssueKind Kind, int EditIndex, int RelatedEditIndex);
