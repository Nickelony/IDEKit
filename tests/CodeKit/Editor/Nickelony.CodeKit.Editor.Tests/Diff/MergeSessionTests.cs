using Nickelony.CodeKit.Editor.Diff;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class MergeSessionTests
{
	private const string Base = "a\nb\nc\nd\ne\n";
	private const string Current = "a\nX\nc\nY\ne\n";
	private const string Incoming = "a\nP\nc\nQ\ne\n";

	private const string FirstMarkers = "<<<<<<< ours\nX\n=======\nP\n>>>>>>> theirs\n";
	private const string SecondMarkers = "<<<<<<< ours\nY\n=======\nQ\n>>>>>>> theirs\n";

	/// <summary>
	/// A string that stands in for the result editor: it applies each change and reports it to the session
	/// as an editor would.
	/// </summary>
	private sealed class FakeDocument
	{
		internal FakeDocument(MergeSession session)
		{
			Session = session;
			Text = session.InitialText;
		}

		internal MergeSession Session { get; }

		internal string Text { get; private set; }

		internal bool Replace(int offset, int length, string newText)
		{
			Text = Text[..offset] + newText + Text[(offset + length)..];

			return Session.HandleTextChanged(
				offset,
				removedLength: length,
				insertedLength: newText.Length,
				readText: range => Text.Substring(range.Offset, range.Length)
			);
		}

		internal void Resolve(int segmentIndex, MergeResolution resolution)
		{
			DiffEdit edit = Session.Resolve(segmentIndex, resolution);
			Text = edit.ApplyTo(Text);
		}
	}

	private static MergeSession CreateSession() => new(ThreeWayMerger.Merge(Base, Current, Incoming));

	[TestMethod]
	public void Constructor_ShowsTheMergeWithTheMarkersOfEveryOpenConflict_AndTheTextOfEachSide()
	{
		MergeSession session = CreateSession();

		Assert.AreEqual("a\n" + FirstMarkers + "c\n" + SecondMarkers + "e\n", session.InitialText);
		Assert.AreEqual(Base, session.GetSideText(MergeSide.Base));
		Assert.AreEqual(Current, session.GetSideText(MergeSide.Current));
		Assert.AreEqual(Incoming, session.GetSideText(MergeSide.Incoming));
		Assert.AreEqual(2, session.UnresolvedCount);
		Assert.IsFalse(session.IsResolved);
	}

	[TestMethod]
	public void GetConflictRegions_ReportEachConflictWhereItsMarkersSit()
	{
		MergeSession session = CreateSession();

		IReadOnlyList<MergeRegion> regions = session.GetConflictRegions();

		Assert.HasCount(2, regions);
		Assert.AreEqual(new TextRange(2, FirstMarkers.Length), regions[0].Range);
		Assert.AreEqual(new TextRange(2 + FirstMarkers.Length + 2, SecondMarkers.Length), regions[1].Range);
		Assert.IsTrue(regions.All(region => region.State == MergeConflictState.Unresolved));

		MergeConflictState state = session.GetState(regions[0].SegmentIndex);
		Assert.AreEqual(MergeConflictState.Unresolved, state);
	}

	[TestMethod]
	public void GetSideRange_FindsTheLinesOfAConflictInEachSide()
	{
		MergeSession session = CreateSession();
		int first = session.Result.Conflicts[0].Index;

		Assert.AreEqual(new TextRange(2, 2), session.GetSideRange(first, MergeSide.Base));
		Assert.AreEqual(new TextRange(2, 2), session.GetSideRange(first, MergeSide.Current));
		Assert.AreEqual(new TextRange(2, 2), session.GetSideRange(first, MergeSide.Incoming));
		Assert.AreEqual(new TextRange(0, 2), session.GetSideRange(0, MergeSide.Current));
	}

	[TestMethod]
	[DataRow(MergeResolution.AcceptCurrent, "X\n", MergeConflictState.Current)]
	[DataRow(MergeResolution.AcceptIncoming, "P\n", MergeConflictState.Incoming)]
	[DataRow(MergeResolution.AcceptBoth, "X\nP\n", MergeConflictState.Both)]
	[DataRow(MergeResolution.Ignore, "b\n", MergeConflictState.Ignored)]
	public void Resolve_WritesTheLinesOfTheResolution_AndMovesTheRegionsBehindIt(MergeResolution resolution, string lines, MergeConflictState state)
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		document.Resolve(first, resolution);

		Assert.AreEqual("a\n" + lines + "c\n" + SecondMarkers + "e\n", document.Text);
		Assert.AreEqual(state, document.Session.GetState(first));
		Assert.AreEqual(1, document.Session.UnresolvedCount);
		Assert.AreEqual(new TextRange(2, lines.Length), document.Session.GetResultRange(first));
		Assert.AreEqual(new TextRange(2 + lines.Length + 2, SecondMarkers.Length), document.Session.GetResultRange(second));

		document.Resolve(second, MergeResolution.AcceptCurrent);

		Assert.IsTrue(document.Session.IsResolved);
		Assert.AreEqual("a\n" + lines + "c\nY\ne\n", document.Text);
	}

	[TestMethod]
	public void Reopen_PutsTheMarkersBack()
	{
		var document = new FakeDocument(CreateSession());
		int first = document.Session.Result.Conflicts[0].Index;

		document.Resolve(first, MergeResolution.AcceptBoth);

		DiffEdit edit = document.Session.Reopen(first);

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(document.Session.InitialText, edit.ApplyTo(document.Text));
	}

	[TestMethod]
	public void HandleTextChanged_TypingInsideAnOpenConflict_MakesItEdited_AndKeepsTheOtherConflictsAlone()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		// One marker line is gone, but the others still mark the conflict as open.
		Assert.IsFalse(document.Replace(offset: 2, length: "<<<<<<< ours\n".Length, newText: string.Empty));
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));

		int remaining = FirstMarkers.Length - "<<<<<<< ours\n".Length;

		Assert.IsTrue(document.Replace(offset: 2, length: remaining, newText: "mine\n"));

		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(second));
		Assert.AreEqual(1, document.Session.UnresolvedCount);
		Assert.AreEqual(new TextRange(2, "mine\n".Length), document.Session.GetResultRange(first));
		Assert.AreEqual(document.Text.IndexOf(SecondMarkers, StringComparison.Ordinal), document.Session.GetResultRange(second).Offset);
	}

	[TestMethod]
	public void HandleTextChanged_FurtherTypingInAnEditedConflict_ChangesNoState_AndKeepsTheEditedLines()
	{
		var document = new FakeDocument(CreateSession());
		int first = document.Session.Result.Conflicts[0].Index;

		document.Replace(offset: 2, length: FirstMarkers.Length, newText: "mine\n");

		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: "more "));

		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));
		Assert.AreEqual("a\nmore mine\nc\n" + SecondMarkers + "e\n", document.Text);
		Assert.AreSequenceEqual(["more mine\n"], [.. document.Session.Result.GetSegmentLines(first)]);
	}

	[TestMethod]
	public void HandleTextChanged_AnEditedConflictThatMatchesAnActionAgain_TakesTheStateOfThatAction()
	{
		var document = new FakeDocument(CreateSession());
		int first = document.Session.Result.Conflicts[0].Index;

		document.Replace(offset: 2, length: FirstMarkers.Length, newText: "oops\n");
		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));

		document.Replace(offset: 2, length: "oops\n".Length, newText: "X\nP\n");
		Assert.AreEqual(MergeConflictState.Both, document.Session.GetState(first));

		document.Replace(offset: 2, length: "X\nP\n".Length, newText: FirstMarkers);

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(document.Session.InitialText, document.Text);
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfAnAction_ReopensTheConflict()
	{
		var document = new FakeDocument(CreateSession());
		int first = document.Session.Result.Conflicts[0].Index;

		document.Resolve(first, MergeResolution.AcceptIncoming);

		// What undoing the replacement does to the editor: the resolved lines go, the markers return.
		Assert.IsTrue(document.Replace(offset: 2, length: "P\n".Length, newText: FirstMarkers));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(2, document.Session.UnresolvedCount);
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfTheRemovalOfAConflict_BringsItBackInPlace()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		document.Replace(offset: 2, length: FirstMarkers.Length, newText: string.Empty);

		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(2, 0), document.Session.GetResultRange(first));

		Assert.IsTrue(document.Replace(offset: 2, length: 0, newText: FirstMarkers));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(2, FirstMarkers.Length), document.Session.GetResultRange(first));
		Assert.AreEqual(new TextRange(2 + FirstMarkers.Length + 2, SecondMarkers.Length), document.Session.GetResultRange(second));
		Assert.AreEqual(2, document.Session.UnresolvedCount);
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfTheRemovalOfAConflictThatHadTypedText_BringsItBackInPlace()
	{
		var document = new FakeDocument(CreateSession());
		int first = document.Session.Result.Conflicts[0].Index;

		document.Replace(offset: 2 + "<<<<<<< ours\nX".Length, length: 0, newText: " by hand");

		string typed = FirstMarkers.Replace("X\n", "X by hand\n", StringComparison.Ordinal);

		Assert.AreEqual("a\n" + typed + "c\n" + SecondMarkers + "e\n", document.Text);

		document.Replace(offset: 2, length: typed.Length, newText: string.Empty);
		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));

		Assert.IsTrue(document.Replace(offset: 2, length: 0, newText: typed));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(2, typed.Length), document.Session.GetResultRange(first));
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfAnActionThatLeftNoLines_ReopensTheConflict_AndTypingAtThatPointBelongsToTheNextRegion()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("a\nb\nc\n", "a\nc\n", "a\nB\nc\n")));
		int conflict = document.Session.Result.Conflicts[0].Index;

		string markers = "<<<<<<< ours\n=======\nB\n>>>>>>> theirs\n";

		document.Resolve(conflict, MergeResolution.AcceptCurrent);

		Assert.AreEqual("a\nc\n", document.Text);
		Assert.AreEqual(new TextRange(2, 0), document.Session.GetResultRange(conflict));

		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: "typed "));
		Assert.AreEqual(MergeConflictState.Current, document.Session.GetState(conflict));
		Assert.AreEqual(new TextRange(2, 0), document.Session.GetResultRange(conflict));

		document.Replace(offset: 2, length: "typed ".Length, newText: string.Empty);

		Assert.IsTrue(document.Replace(offset: 2, length: 0, newText: markers));
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(conflict));
		Assert.AreEqual(new TextRange(2, markers.Length), document.Session.GetResultRange(conflict));
	}

	[TestMethod]
	public void HandleTextChanged_AnEditOutsideEveryConflict_MovesTheRegionsAndSettlesNothing()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		Assert.IsFalse(document.Replace(offset: 0, length: 1, newText: "header\n"));

		Assert.AreEqual(2, document.Session.UnresolvedCount);
		Assert.AreEqual(new TextRange(2 + "header\n".Length - 1, FirstMarkers.Length), document.Session.GetResultRange(first));
		Assert.AreEqual(document.Text.IndexOf(SecondMarkers, StringComparison.Ordinal), document.Session.GetResultRange(second).Offset);
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(second));
	}

	[TestMethod]
	public void HandleTextChanged_ALineTypedAtTheFirstColumnOfAnOpenConflict_BelongsToTheRegionBefore_AndSurvivesAResolve()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		const string typed = "kept\n";

		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: typed));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(0, 2 + typed.Length), document.Session.GetResultRange(first - 1));
		Assert.AreEqual(new TextRange(2 + typed.Length, FirstMarkers.Length), document.Session.GetResultRange(first));

		document.Resolve(first, MergeResolution.AcceptCurrent);

		Assert.AreEqual("a\nkept\nX\nc\n" + SecondMarkers + "e\n", document.Text);
	}

	[TestMethod]
	public void HandleTextChanged_AnEnterAtTheFirstColumnOfAResolvedConflict_BelongsToTheRegionBefore_AndKeepsItsState()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;

		document.Resolve(first, MergeResolution.AcceptCurrent);

		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: "\n"));

		Assert.AreEqual("a\n\nX\nc\n" + SecondMarkers + "e\n", document.Text);
		Assert.AreEqual(MergeConflictState.Current, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(3, "X\n".Length), document.Session.GetResultRange(first));
	}

	[TestMethod]
	public void HandleTextChanged_AMarkerLineThatAnUndoBringsBackAtTheFirstColumnOfAConflict_StaysInTheConflict()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		const string marker = "<<<<<<< ours\n";

		document.Replace(offset: 2, length: marker.Length, newText: string.Empty);
		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: marker));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(first));
		Assert.AreEqual(new TextRange(2, FirstMarkers.Length), document.Session.GetResultRange(first));
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfTheDeletionOfTheFirstLineOfAResolvedConflict_RestoresItInsideTheConflict()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("a\nb\nc\n", "a\nX1\nX2\nc\n", "a\nP\nc\n")));
		int conflict = document.Session.Result.Conflicts[0].Index;

		document.Resolve(conflict, MergeResolution.AcceptCurrent);

		Assert.AreEqual("a\nX1\nX2\nc\n", document.Text);

		document.Replace(offset: 2, length: "X1\n".Length, newText: string.Empty);
		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(conflict));

		Assert.IsTrue(document.Replace(offset: 2, length: 0, newText: "X1\n"));

		Assert.AreEqual(MergeConflictState.Current, document.Session.GetState(conflict));
		Assert.AreEqual(new TextRange(2, "X1\nX2\n".Length), document.Session.GetResultRange(conflict));
		Assert.AreEqual(new TextRange(0, 2), document.Session.GetResultRange(conflict - 1));

		document.Resolve(conflict, MergeResolution.AcceptIncoming);

		Assert.AreEqual("a\nP\nc\n", document.Text);
	}

	[TestMethod]
	public void HandleTextChanged_ALineTypedAtTheStartOfAConflictThatIsTheFirstRegion_StaysOutOfTheConflict()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("b\nc\n", "X\nc\n", "P\nc\n")));
		int conflict = document.Session.Result.Conflicts[0].Index;
		const string typed = "kept\n";

		Assert.AreEqual(0, document.Session.GetResultRange(conflict).Offset);
		Assert.IsFalse(document.Replace(offset: 0, length: 0, newText: typed));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(conflict));
		Assert.AreEqual(typed.Length, document.Session.GetResultRange(conflict).Offset);

		Assert.IsFalse(document.Replace(offset: 2, length: 0, newText: "x"));

		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(conflict));
		Assert.AreEqual(typed.Length + 1, document.Session.GetResultRange(conflict).Offset);

		document.Resolve(conflict, MergeResolution.AcceptCurrent);

		Assert.AreEqual("kexpt\nX\nc\n", document.Text);
		Assert.AreEqual(-1, document.Session.FindConflictAt(0));
		Assert.AreEqual(conflict, document.Session.FindConflictAt(typed.Length + 1));
	}

	[TestMethod]
	public void HandleTextChanged_ADeletionFromTheTextAheadOfTheFirstRegionIntoItsConflict_EditsTheConflictOnly()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("b\nc\n", "X\nc\n", "P\nc\n")));
		int conflict = document.Session.Result.Conflicts[0].Index;

		document.Replace(offset: 0, length: 0, newText: "kept\n");

		Assert.IsFalse(document.Replace(offset: 2, length: "pt\n<<<<<<< ours\n".Length, newText: string.Empty));

		Assert.AreEqual("keX\n=======\nP\n>>>>>>> theirs\nc\n", document.Text);
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(conflict));
	}

	[TestMethod]
	public void HandleTextChanged_AnUndoOfADeletionFromTheLineBeforeIntoTheMarkerLineOfAConflict_KeepsThatLineOutOfTheConflict()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("a\nb\nc\n", "a\nX\nc\n", "a\nP\nc\n")));

		int conflict = document.Session.Result.Conflicts[0].Index;

		const string removed = "a\n<<<<<<< ours\n";
		const string markers = "<<<<<<< ours\nX\n=======\nP\n>>>>>>> theirs\n";

		document.Replace(offset: 0, length: removed.Length, newText: string.Empty);
		document.Replace(offset: 0, length: 0, newText: removed);

		Assert.AreEqual("a\n" + markers + "c\n", document.Text);
		Assert.AreEqual(MergeConflictState.Unresolved, document.Session.GetState(conflict));
		Assert.AreEqual(new TextRange(0, 2), document.Session.GetResultRange(conflict - 1));
		Assert.AreEqual(new TextRange(2, markers.Length), document.Session.GetResultRange(conflict));

		document.Resolve(conflict, MergeResolution.AcceptCurrent);

		Assert.AreEqual("a\nX\nc\n", document.Text);
	}

	[TestMethod]
	public void HandleTextChanged_ADeletionAcrossTwoConflicts_EditsBoth()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		int end = document.Text.IndexOf(SecondMarkers, StringComparison.Ordinal) + SecondMarkers.Length;

		Assert.IsTrue(document.Replace(offset: 2, length: end - 2, newText: string.Empty));

		Assert.AreEqual("a\ne\n", document.Text);
		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(first));
		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(second));
		Assert.IsTrue(document.Session.IsResolved);
	}

	[TestMethod]
	public void HandleTextChanged_AppendingAtTheEndOfTheText_BelongsToTheLastRegion()
	{
		var document = new FakeDocument(new MergeSession(ThreeWayMerger.Merge("a\nb", "a\nours", "a\ntheirs")));
		int conflict = document.Session.Result.Conflicts[0].Index;

		Assert.AreEqual(conflict, document.Session.FindConflictAt(document.Text.Length));

		document.Resolve(conflict, MergeResolution.AcceptCurrent);

		Assert.AreEqual("a\nours", document.Text);
		Assert.AreEqual(conflict, document.Session.FindConflictAt(document.Text.Length));

		Assert.IsTrue(document.Replace(offset: document.Text.Length, length: 0, newText: "\nmore"));

		Assert.AreEqual(MergeConflictState.Edited, document.Session.GetState(conflict));
	}

	[TestMethod]
	public void FindNextUnresolved_StepsDownTheOpenConflicts_AndWrapsAround()
	{
		MergeSession session = CreateSession();

		int first = session.Result.Conflicts[0].Index;
		int second = session.Result.Conflicts[1].Index;

		Assert.AreEqual(first, session.FindNextUnresolved(0));
		Assert.AreEqual(second, session.FindNextUnresolved(session.GetResultRange(first).Offset));
		Assert.AreEqual(first, session.FindNextUnresolved(session.GetResultRange(second).Offset));
		Assert.AreEqual(first, session.FindNextUnresolved(session.InitialText.Length));
	}

	[TestMethod]
	public void FindPreviousUnresolved_StepsUpTheOpenConflicts_AndWrapsAround()
	{
		MergeSession session = CreateSession();

		int first = session.Result.Conflicts[0].Index;
		int second = session.Result.Conflicts[1].Index;

		Assert.AreEqual(second, session.FindPreviousUnresolved(session.InitialText.Length));
		Assert.AreEqual(first, session.FindPreviousUnresolved(session.GetResultRange(second).Offset));
		Assert.AreEqual(second, session.FindPreviousUnresolved(session.GetResultRange(first).Offset));
		Assert.AreEqual(second, session.FindPreviousUnresolved(0));
	}

	[TestMethod]
	public void FindNextAndPreviousUnresolved_SkipSettledConflicts_AndReportNoneWhenAllAreSettled()
	{
		var document = new FakeDocument(CreateSession());

		int first = document.Session.Result.Conflicts[0].Index;
		int second = document.Session.Result.Conflicts[1].Index;

		document.Resolve(first, MergeResolution.AcceptCurrent);

		Assert.AreEqual(second, document.Session.FindNextUnresolved(0));
		Assert.AreEqual(second, document.Session.FindPreviousUnresolved(document.Text.Length));

		document.Resolve(second, MergeResolution.AcceptCurrent);

		Assert.AreEqual(-1, document.Session.FindNextUnresolved(0));
		Assert.AreEqual(-1, document.Session.FindPreviousUnresolved(0));
	}

	[TestMethod]
	public void FindConflictAt_FindsTheConflictThatHoldsTheOffset()
	{
		MergeSession session = CreateSession();
		int first = session.Result.Conflicts[0].Index;
		TextRange range = session.GetResultRange(first);

		Assert.AreEqual(-1, session.FindConflictAt(range.Offset - 1));
		Assert.AreEqual(first, session.FindConflictAt(range.Offset));
		Assert.AreEqual(first, session.FindConflictAt(range.EndOffset - 1));
		Assert.AreEqual(-1, session.FindConflictAt(range.EndOffset));
	}

	[TestMethod]
	public void Constructor_AMergeWithDecisions_ShowsThem()
	{
		MergeResult merged = ThreeWayMerger.Merge(Base, Current, Incoming).DecideAll(MergeDecision.Incoming);
		var session = new MergeSession(merged);

		Assert.AreEqual(Incoming, session.InitialText);
		Assert.IsTrue(session.IsResolved);
		Assert.IsTrue(session.GetConflictRegions().All(region => region.State == MergeConflictState.Incoming));
	}

	[TestMethod]
	public void Arguments_OutOfRange_AreRejected()
	{
		MergeSession session = CreateSession();

		Assert.Throws<ArgumentNullException>(() => new MergeSession(null!));
		Assert.Throws<ArgumentNullException>(() => session.HandleTextChanged(offset: 0, removedLength: 0, insertedLength: 0, readText: null!));

		Assert.Throws<ArgumentOutOfRangeException>(() =>
			session.HandleTextChanged(offset: -1, removedLength: 0, insertedLength: 0, readText: _ => string.Empty)
		);

		Assert.Throws<ArgumentOutOfRangeException>(() => session.Resolve(0, MergeResolution.AcceptCurrent));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.Resolve(session.Result.Conflicts[0].Index, (MergeResolution)99));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.Reopen(99));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.GetState(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.GetResultRange(-1));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.GetSideRange(0, (MergeSide)9));
		Assert.Throws<ArgumentOutOfRangeException>(() => session.GetSideText((MergeSide)9));
	}

	[TestMethod]
	public void ResolutionChangedEventArgs_ReportTheCountOfOpenConflicts()
	{
		MergeResult merged = ThreeWayMerger.Merge(Base, Current, Incoming);

		var open = new ResolutionChangedEventArgs(merged);
		var settled = new ResolutionChangedEventArgs(merged.DecideAll(MergeDecision.Current));

		Assert.AreEqual(2, open.UnresolvedCount);
		Assert.IsFalse(open.IsResolved);
		Assert.AreEqual(0, settled.UnresolvedCount);
		Assert.IsTrue(settled.IsResolved);
		Assert.AreSame(merged, open.Result);
		Assert.Throws<ArgumentNullException>(() => new ResolutionChangedEventArgs(null!));
	}
}
