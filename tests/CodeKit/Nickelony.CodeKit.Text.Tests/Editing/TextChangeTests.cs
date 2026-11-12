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
