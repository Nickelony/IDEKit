using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>
/// The state of one reviewed document: the two sides of the change that is still pending, and the hunks between them.
/// </summary>
/// <param name="DocumentUri">The URI the document has now, which changes when the document is renamed.</param>
/// <param name="DocumentKey">The identity of the document, which stays the same through a rename.</param>
/// <param name="OriginalText">
/// The text the document held when the review started or last
/// diffed it again, which <see cref="ChangeReviewSession.RestoreAsync"/> restores.
/// </param>
/// <param name="BeforeText">
/// The text without the pending hunks, which is the original side of <paramref name="Diff"/>.
/// </param>
/// <param name="AfterText">
/// The text with the pending hunks, which is the modified side of <paramref name="Diff"/>.
/// </param>
/// <param name="IsApplied">
/// Whether the document holds <paramref name="AfterText"/>, because an outside writer applied the change,
/// and not <paramref name="BeforeText"/>, because the change is a proposal.
/// </param>
/// <param name="Diff">The pending hunks, from <paramref name="BeforeText"/> to <paramref name="AfterText"/>.</param>
/// <param name="AcceptedHunkCount">
/// The number of hunks the person accepted and that still hold. A decision that changed the document
/// and that the person undid in the editor is pending again after the next refresh, so it counts no more.
/// </param>
/// <param name="RejectedHunkCount">
/// The number of hunks the person rejected, counted as <paramref name="AcceptedHunkCount"/> is.
/// </param>
/// <remarks>
/// <para>
/// A person accepts a hunk to have the document hold its lines of <paramref name="AfterText"/>,
/// and rejects it to have the document hold its lines of <paramref name="BeforeText"/>. A proposal changes the document
/// when the person accepts a hunk, and an applied change changes it when the person rejects one.
/// </para>
/// <para>
/// The record is a snapshot: an action of the session produces a new one, and the earlier ones keep their values.
/// </para>
/// </remarks>
public sealed record ChangeReviewDocument(
	DocumentUri DocumentUri,
	DocumentKey DocumentKey,
	string OriginalText,
	string BeforeText,
	string AfterText,
	bool IsApplied,
	DiffResult Diff,
	int AcceptedHunkCount,
	int RejectedHunkCount
)
{
	/// <summary>The text the document holds now, as far as the review knows.</summary>
	public string CurrentText => IsApplied ? AfterText : BeforeText;

	/// <summary>Whether no hunk is pending, so the person settled the whole change for this document.</summary>
	public bool IsResolved => !Diff.HasChanges;
}
