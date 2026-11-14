using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Documents.Views.Review;

// The mutable state of one reviewed document. The session changes it only while it holds its gate.
//
// A change runs from the before text to the after text, and the pending hunks are their diff. The document holds one of the two: the before text
// while the change is a proposal, and the after text once it is applied. Accepting a hunk gives the before text its lines, and rejecting one gives
// the after text the lines of the before text, so the document changes with whichever of the two it holds.
internal sealed class ReviewedState
{
	private int _acceptedCount;
	private int _rejectedCount;

	// The session follows a rename while it holds its gate, and a handler on another thread reads the URI to name the document.
	private volatile DocumentUri _documentUri;

	internal ReviewedState(DocumentUri documentUri, DocumentSnapshot snapshot, string other, bool isApplied)
	{
		_documentUri = documentUri;

		DocumentKey = snapshot.DocumentKey;
		Snapshot = snapshot;
		IsApplied = isApplied;
		Original = snapshot.Content;
		Current = Original;
		Other = other;
		Diff = Compare();
	}

	// The URI the review names the document by, which follows a rename of the document.
	internal DocumentUri DocumentUri => _documentUri;

	// The identity that survives a rename, so a change of the store finds the document whatever its URI is.
	internal DocumentKey DocumentKey { get; }

	// Whether the document is closed, so the review of it ended and no action touches it.
	internal bool IsEnded { get; private set; }

	// Whether the document holds the after text of the change, as it does once an outside writer applied it.
	internal bool IsApplied { get; }

	// The latest snapshot the review saw, which names the version a replacement expects.
	internal DocumentSnapshot Snapshot { get; private set; }

	internal string Original { get; private set; }

	// The text the review expects the document to hold.
	internal string Current { get; private set; }

	// The text of the other side of the change: the proposal, or the text before an applied change.
	internal string Other { get; private set; }

	internal string Before => IsApplied ? Other : Current;

	internal string After => IsApplied ? Current : Other;

	internal DiffResult Diff { get; private set; }

	// The text of a replacement the session has in flight, which the change event of that replacement must not report as an outside change.
	internal volatile string? Writing;

	// Whether the text is one the review expects to find in the store.
	internal bool Knows(string text) =>
		string.Equals(text, Current, StringComparison.Ordinal) || string.Equals(text, Writing, StringComparison.Ordinal);

	// Names the document by the URI the store gave it.
	internal void Follow(DocumentUri renamed) => _documentUri = renamed;

	internal void End() => IsEnded = true;

	// Takes the snapshot the store holds, and diffs again when its text is not the current text. Returns whether it did.
	//
	// The other side is the proposal or the text before an applied change, and it does not contain what the person typed. It takes the typed text in
	// through a three-way merge against the text the review last diffed, so a hunk never removes the person's lines. A region that the typing and the
	// other side both changed keeps the typed lines and then the lines of the other side, so the person decides about the second version.
	internal bool Observe(DocumentSnapshot snapshot)
	{
		Snapshot = snapshot;

		string text = snapshot.Content;

		if (string.Equals(text, Current, StringComparison.Ordinal))
			return false;

		int pending = Diff.Hunks.Count;

		Other = ThreeWayMerger.Merge(baseText: Original, ourText: text, theirText: Other).DecideAll(MergeDecision.Both).GetText();
		Original = text;
		Current = text;
		Diff = Compare();

		ForgetUndoneDecisions(resurfaced: Diff.Hunks.Count - pending);

		return true;
	}

	// Takes the snapshot a replacement stored as the document's text. The pending hunks are not computed again until Settle.
	internal void Take(DocumentSnapshot stored)
	{
		Snapshot = stored;
		Current = stored.Content;
	}

	// Takes the other side of the change after a decision, diffs again and counts the hunks the decision settled.
	internal void Settle(string other, int accepted, int rejected)
	{
		Other = other;
		Diff = Compare();

		_acceptedCount += accepted;
		_rejectedCount += rejected;
	}

	// Forgets the decisions that changed the document, which a restore of its original text takes back.
	internal void ForgetChangingDecisions()
	{
		Diff = Compare();

		if (IsApplied)
			_rejectedCount = 0;
		else
			_acceptedCount = 0;
	}

	internal DiffHunk? FindHunk(DiffHunk hunk)
	{
		foreach (DiffHunk pending in Diff.Hunks)
		{
			if (pending.Original == hunk.Original && pending.Modified == hunk.Modified)
				return pending;
		}

		return null;
	}

	internal ChangeReviewDocument ToDocument()
	{
		return new(
			DocumentUri,
			DocumentKey,
			OriginalText: Original,
			BeforeText: Before,
			AfterText: After,
			IsApplied,
			Diff,
			AcceptedHunkCount: _acceptedCount,
			RejectedHunkCount: _rejectedCount
		);
	}

	// A hunk that is pending again after a rebase was settled before, so the person undid the decision that settled it. Only a decision that
	// changed the document can be undone in an editor, so only that count drops.
	private void ForgetUndoneDecisions(int resurfaced)
	{
		if (resurfaced <= 0)
			return;

		if (IsApplied)
			_rejectedCount = Math.Max(0, _rejectedCount - resurfaced);
		else
			_acceptedCount = Math.Max(0, _acceptedCount - resurfaced);
	}

	private DiffResult Compare() => LineDiffer.Compare(Before, After);
}
