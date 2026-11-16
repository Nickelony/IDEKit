namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// One run of changed lines: the original lines it replaces, the modified lines that replace them and the changes
/// inside them.
/// </summary>
/// <param name="Original">The replaced original lines; empty for an insertion.</param>
/// <param name="Modified">The replacing modified lines; empty for a deletion.</param>
/// <param name="InlineChanges">
/// The word or character runs that differ inside the hunk, in text order. The list is empty
/// for an insertion, a deletion, a diff that computed no inline changes and a hunk too large for the inline search.
/// </param>
/// <remarks>
/// Two hunks of one diff never touch, so each is staged or reverted on its own. Records compare the list by reference.
/// </remarks>
public sealed record DiffHunk(LineSpan Original, LineSpan Modified, IReadOnlyList<InlineChange> InlineChanges)
{
	/// <summary>Whether the hunk adds lines and removes none.</summary>
	public bool IsInsertion => Original.IsEmpty;

	/// <summary>Whether the hunk removes lines and adds none.</summary>
	public bool IsDeletion => Modified.IsEmpty;
}
