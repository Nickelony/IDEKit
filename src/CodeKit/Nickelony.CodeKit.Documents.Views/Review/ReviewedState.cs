using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Documents.Views.Review;

// The mutable state of one reviewed document. The session changes it only while it holds its gate.
internal sealed class ReviewedState
{
	private int _acceptedCount;
	private int _rejectedCount;

	internal ReviewedState(DocumentUri documentUri, DocumentSnapshot snapshot, string proposed)
	{
		DocumentUri = documentUri;
		Snapshot = snapshot;
		Original = snapshot.Content;
		Current = Original;
		Proposed = proposed;
		Diff = LineDiffer.Compare(Current, Proposed);
	}

	internal DocumentUri DocumentUri { get; }

	// The latest snapshot the review saw, which names the version a replacement expects.
	internal DocumentSnapshot Snapshot { get; private set; }

	internal string Original { get; private set; }

	internal string Current { get; private set; }

	internal string Proposed { get; private set; }

	internal DiffResult Diff { get; private set; }

	// The text of a replacement the session has in flight, which the change event of that replacement must not report as an outside change.
	internal volatile string? Writing;

	// Whether the text is one the review expects to find in the store.
	internal bool Knows(string text) =>
		string.Equals(text, Current, StringComparison.Ordinal) || string.Equals(text, Writing, StringComparison.Ordinal);

	// Takes the snapshot the store holds, and diffs again when its text is not the current text. Returns whether it did.
	internal bool Observe(DocumentSnapshot snapshot)
	{
		Snapshot = snapshot;

		string text = snapshot.Content;

		if (string.Equals(text, Current, StringComparison.Ordinal))
			return false;

		Original = text;
		Current = text;
		Diff = LineDiffer.Compare(Current, Proposed);

		return true;
	}

	internal void Accept(DocumentSnapshot stored, int hunkCount)
	{
		Snapshot = stored;
		Current = stored.Content;
		Diff = LineDiffer.Compare(Current, Proposed);

		_acceptedCount += hunkCount;
	}

	internal void Reject(string proposed, int rejected)
	{
		Proposed = proposed;
		Diff = LineDiffer.Compare(Current, Proposed);

		_rejectedCount += rejected;
	}

	internal void ForgetAccepted() => _acceptedCount = 0;

	internal DiffHunk? FindHunk(DiffHunk hunk)
	{
		foreach (DiffHunk pending in Diff.Hunks)
		{
			if (pending.Original == hunk.Original && pending.Modified == hunk.Modified)
				return pending;
		}

		return null;
	}

	internal ChangeReviewDocument ToDocument() => new(DocumentUri, OriginalText: Original, CurrentText: Current, ProposedText: Proposed, Diff, AcceptedHunkCount: _acceptedCount, RejectedHunkCount: _rejectedCount);
}
