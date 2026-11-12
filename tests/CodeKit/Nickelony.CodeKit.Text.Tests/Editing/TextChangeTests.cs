using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class TextChangeTests
{
	[TestMethod]
	[DataRow("word", true)]
	[DataRow("snake_case9", true)]
	[DataRow("x", true)]
	[DataRow("", false)]
	[DataRow("a b", false)]
	[DataRow("(", false)]
	[DataRow("a.b", false)]
	[DataRow("\n", false)]
	[DataRow("\U00020000", true, DisplayName = "ALetterOfTheSupplementaryPlane")]
	[DataRow("a\U0001D431_", true, DisplayName = "AMathematicalLetterInsideAWord")]
	[DataRow("\U0001F600", false, DisplayName = "AnEmojiIsNoWordCharacter")]
	[DataRow("\uD800", false, DisplayName = "ALoneSurrogateIsNoWordCharacter")]
	public void FromInsertedText_StatesWhetherTheTextHoldsOnlyWordCharacters(string insertedText, bool expected)
	{
		TextChange change = TextChange.FromInsertedText(offset: 4, removedLength: 2, insertedText);

		Assert.AreEqual(4, change.Offset);
		Assert.AreEqual(2, change.RemovedLength);
		Assert.AreEqual(insertedText.Length, change.InsertedLength);
		Assert.AreEqual(expected, change.InsertsWordCharacters);
	}

	[TestMethod]
	public void FromInsertedText_NullText_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TextChange.FromInsertedText(offset: 0, removedLength: 0, insertedText: null!));

	[TestMethod]
	public void Record_AChangeThatStatesWordCharacters_IsHeldForTheCarry()
	{
		var tracker = new ChangeTracker();
		long since = tracker.Version;

		tracker.Record(TextChange.FromInsertedText(offset: 1, removedLength: 0, insertedText: "ab"));

		Assert.AreEqual(since + 1, tracker.Version);
		Assert.IsTrue(tracker.TryMap(Prepare(4, 3), since, out PreparedTextEdits? mapped));
		Assert.AreEqual(new TextRange(6, 3), mapped.Operations[0].Range);
	}

	[TestMethod]
	public void TryGetChangesSince_ReturnsTheChangesMadeAfterTheVersionInOrder()
	{
		var tracker = new ChangeTracker();

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		long since = tracker.Version;

		tracker.Record(new TextChange(Offset: 4, RemovedLength: 2, InsertedLength: 0));
		tracker.Record(TextChange.FromInsertedText(offset: 1, removedLength: 0, insertedText: "ab"));

		Assert.IsTrue(tracker.TryGetChangesSince(since, out IReadOnlyList<TextChange>? changes));
		Assert.HasCount(2, changes);
		Assert.AreEqual(new TextChange(Offset: 4, RemovedLength: 2, InsertedLength: 0), changes[0]);
		Assert.AreEqual(new TextChange(Offset: 1, RemovedLength: 0, InsertedLength: 2, InsertsWordCharacters: true), changes[1]);
	}

	[TestMethod]
	public void TryGetChangesSince_TheCurrentVersion_ReturnsNoChange()
	{
		var tracker = new ChangeTracker();

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		Assert.IsTrue(tracker.TryGetChangesSince(tracker.Version, out IReadOnlyList<TextChange>? changes));
		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public void TryGetChangesSince_ADiscardedResetOrFutureVersion_ReturnsFalse()
	{
		var tracker = new ChangeTracker();
		long first = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));
		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		Assert.IsFalse(tracker.TryGetChangesSince(tracker.Version + 1, out IReadOnlyList<TextChange>? changes));
		Assert.IsNull(changes);

		tracker.Discard(first + 1);

		Assert.IsFalse(tracker.TryGetChangesSince(first, out _));
		Assert.IsTrue(tracker.TryGetChangesSince(first + 1, out changes));
		Assert.HasCount(1, changes);

		tracker.Reset();

		Assert.IsFalse(tracker.TryGetChangesSince(first + 1, out _));
	}

	[TestMethod]
	public void Record_ANegativeLength_Throws()
	{
		var tracker = new ChangeTracker();

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(new TextChange(Offset: 0, RemovedLength: -1, InsertedLength: 0)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(new TextChange(Offset: -1, RemovedLength: 0, InsertedLength: 0)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: -1)));
	}

	private static PreparedTextEdits Prepare(int offset, int length) =>
		TextEditKernel.Prepare([new TextEditOperation(new TextRange(offset, length), "X", editIndex: 0)]).Edits;
}
