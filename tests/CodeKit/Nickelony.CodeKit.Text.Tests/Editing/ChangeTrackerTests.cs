using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class ChangeTrackerTests
{
	// The text the edits address is "0123456789", and each test edits the range [4, 7).
	private static PreparedTextEdits Replacing4To7() => Prepare((4, 3, "X"));

	[TestMethod]
	public void TryMap_NoChangeSinceTheVersion_ReturnsTheSameBatch()
	{
		var tracker = new ChangeTracker();
		PreparedTextEdits edits = Replacing4To7();

		Assert.IsTrue(tracker.TryMap(edits, tracker.Version, out PreparedTextEdits? mapped));
		Assert.AreSame(edits, mapped);
	}

	[TestMethod]
	public void TryMap_InsertionBeforeTheEdit_MovesTheEdit()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 1, RemovedLength: 0, InsertedLength: 2));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(6, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_RemovalBeforeTheEdit_MovesTheEditBack()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 3, InsertedLength: 0));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(1, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_ChangeAfterTheEdit_LeavesTheEdit()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 8, RemovedLength: 1, InsertedLength: 5));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(4, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_TextTypedAtTheStartOfTheEdit_StaysOutsideIt()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 4, RemovedLength: 0, InsertedLength: 1));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(5, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_TextTypedAtTheEndOfTheEdit_StaysOutsideIt()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 7, RemovedLength: 0, InsertedLength: 1));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(4, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_TextTypedInsideTheEdit_RefusesTheBatch()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 5, RemovedLength: 0, InsertedLength: 1));

		Assert.IsFalse(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.IsNull(mapped);
	}

	[TestMethod]
	[DataRow(2, 3)]
	[DataRow(6, 3)]
	[DataRow(4, 3)]
	[DataRow(3, 5)]
	public void TryMap_RemovalThatOverlapsTheEdit_RefusesTheBatch(int offset, int removedLength)
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(offset, removedLength, InsertedLength: 0));

		Assert.IsFalse(tracker.TryMap(Replacing4To7(), since, out _));
	}

	[TestMethod]
	public void TryMap_TextTypedAtAnEmptyEdit_MovesTheEditAfterIt()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 4, RemovedLength: 0, InsertedLength: 2));

		Assert.IsTrue(tracker.TryMap(Prepare((4, 0, "X")), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(6, 0), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_SeveralChanges_CarriesTheEditThroughEachInOrder()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		// Each change addresses the text as the earlier ones left it.
		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 3));
		tracker.Record(new TextChange(Offset: 2, RemovedLength: 2, InsertedLength: 0));

		Assert.IsTrue(tracker.TryMap(Replacing4To7(), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(5, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_OneEditOverlappedAmongSeveral_RefusesTheWholeBatch()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 8, RemovedLength: 1, InsertedLength: 1));

		Assert.IsFalse(tracker.TryMap(Prepare((1, 1, "A"), (8, 1, "B")), since, out _));
	}

	[TestMethod]
	public void TryMap_BatchWithSeveralEdits_MovesEachEdit()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 5, RemovedLength: 0, InsertedLength: 3));

		Assert.IsTrue(tracker.TryMap(Prepare((1, 1, "A"), (8, 1, "B")), since, out PreparedTextEdits? mapped));
		Assert.AreSequenceEqual([new TextRange(11, 1), new TextRange(1, 1)], mapped.Operations.Select(operation => operation.Range));
	}

	[TestMethod]
	public void TryMap_AfterReset_RefusesTheEarlierVersions()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Reset();

		Assert.IsFalse(tracker.TryMap(Replacing4To7(), since, out _));
		Assert.IsTrue(tracker.TryMap(Replacing4To7(), tracker.Version, out _));
	}

	[TestMethod]
	public void TryMap_AfterDiscard_RefusesOnlyTheVersionsBeforeIt()
	{
		var tracker = new ChangeTracker();
		long first = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		long second = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));
		tracker.Discard(second);

		Assert.IsFalse(tracker.TryMap(Replacing4To7(), first, out _));
		Assert.IsTrue(tracker.TryMap(Replacing4To7(), second, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(5, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryMap_VersionFromTheFuture_RefusesTheBatch()
	{
		var tracker = new ChangeTracker();
		Assert.IsFalse(tracker.TryMap(Replacing4To7(), tracker.Version + 1, out _));
	}

	[TestMethod]
	public void Record_NegativeArguments_Throw()
	{
		var tracker = new ChangeTracker();

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(-1, 0, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(0, -1, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(0, 0, -1));
	}

	[TestMethod]
	public void TryMap_NullBatch_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChangeTracker().TryMap(null!, 0, out _));

	private static PreparedTextEdits Prepare(params (int Offset, int Length, string NewText)[] edits)
	{
		TextEditOperation[] operations = [.. edits.Select((edit, index) => new TextEditOperation(new TextRange(edit.Offset, edit.Length), edit.NewText, index))];
		return TextEditKernel.Prepare(operations).Edits;
	}
}
