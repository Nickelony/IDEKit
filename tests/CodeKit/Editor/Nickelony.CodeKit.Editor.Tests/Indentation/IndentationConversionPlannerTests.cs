namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class IndentationConversionPlannerTests
{
	private static string Apply(string text, IReadOnlyList<TextIncrementalEdit> edits)
	{
		var builder = new System.Text.StringBuilder(text);

		foreach (TextIncrementalEdit edit in edits.OrderByDescending(edit => edit.Range.Offset))
			builder.Remove(edit.Range.Offset, edit.Range.Length).Insert(edit.Range.Offset, edit.NewText);

		return builder.ToString();
	}

	private const string Mixed = "function f()\n    if x then\n\t\tprint(\"a\tb\")\n  \t  end\n\n    \n\t\nend\n   x\n";

	[TestMethod]
	[DataRow("\n")]
	[DataRow("\r\n")]
	[DataRow("\r")]
	public void PlanToSpaces_AppliedToTheText_GivesWhatConvertIndentationToSpacesGives(string terminator)
	{
		string text = Mixed.Replace("\n", terminator, StringComparison.Ordinal);

		IReadOnlyList<TextIncrementalEdit> edits = IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot(text), 4, IndentationConversionOptions.Default).Edits;

		Assert.AreEqual(WhitespaceOperations.ConvertIndentationToSpaces(text, 4), Apply(text, edits));
	}

	[TestMethod]
	[DataRow("\n")]
	[DataRow("\r\n")]
	[DataRow("\r")]
	public void PlanToTabs_AppliedToTheText_GivesWhatConvertIndentationToTabsGives(string terminator)
	{
		string text = Mixed.Replace("\n", terminator, StringComparison.Ordinal);

		IReadOnlyList<TextIncrementalEdit> edits = IndentationConversionPlanner.PlanToTabs(new StringTextSnapshot(text), 4, IndentationConversionOptions.Default).Edits;

		Assert.AreEqual(WhitespaceOperations.ConvertIndentationToTabs(text, 4), Apply(text, edits));
	}

	[TestMethod]
	[DataRow("\n")]
	[DataRow("\r\n")]
	[DataRow("\r")]
	public void PlanResize_AppliedToTheText_GivesWhatResizeIndentationGives(string terminator)
	{
		string text = Mixed.Replace("\n", terminator, StringComparison.Ordinal);

		IReadOnlyList<TextIncrementalEdit> edits = IndentationConversionPlanner.PlanResize(new StringTextSnapshot(text), 2, 3, IndentationConversionOptions.Default).Edits;

		Assert.AreEqual(WhitespaceOperations.ResizeIndentation(text, 2, 3), Apply(text, edits));
	}

	[TestMethod]
	public void Plans_EveryEdit_ReplacesOnlyTheLeadingSpacesAndTabsOfOneLine()
	{
		var snapshot = new StringTextSnapshot(Mixed);

		foreach (
			IReadOnlyList<TextIncrementalEdit> edits in new[]
			{
				IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits,
				IndentationConversionPlanner.PlanToTabs(snapshot, 4, IndentationConversionOptions.Default).Edits,
				IndentationConversionPlanner.PlanResize(snapshot, 2, 3, IndentationConversionOptions.Default).Edits,
			}
		)
		{
			foreach (TextIncrementalEdit edit in edits)
			{
				ITextLine line = snapshot.GetLineByOffset(edit.Range.Offset);

				Assert.AreEqual(line.Offset, edit.Range.Offset);
				Assert.IsLessThanOrEqualTo(line.EndOffset, edit.Range.EndOffset);
				Assert.IsTrue(snapshot.GetText(edit.Range.Offset, edit.Range.Length).All(character => character is ' ' or '\t'));
				Assert.IsTrue(edit.NewText.All(character => character is ' ' or '\t'));
				Assert.AreNotEqual(snapshot.GetText(edit.Range.Offset, edit.Range.Length), edit.NewText);
			}
		}
	}

	[TestMethod]
	public void Plans_AreInLineOrderAndDisjoint()
	{
		IReadOnlyList<TextIncrementalEdit> edits = IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot(Mixed), 4, IndentationConversionOptions.Default).Edits;

		Assert.IsNotEmpty(edits);

		for (int index = 1; index < edits.Count; index++)
			Assert.IsLessThanOrEqualTo(edits[index].Range.Offset, edits[index - 1].Range.EndOffset);
	}

	[TestMethod]
	public void Plans_OfTextThatNeedsNoChange_AreEmpty()
	{
		var snapshot = new StringTextSnapshot("a\n  b\n\tc\n");

		Assert.IsEmpty(IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot("a\n  b\n"), 4, IndentationConversionOptions.Default).Edits);
		Assert.IsEmpty(IndentationConversionPlanner.PlanToTabs(new StringTextSnapshot("a\n\tb\n  c\n"), 4, IndentationConversionOptions.Default).Edits);
		Assert.IsEmpty(IndentationConversionPlanner.PlanResize(snapshot, 2, 2, IndentationConversionOptions.Default).Edits);
		Assert.IsEmpty(IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot(string.Empty), 4, IndentationConversionOptions.Default).Edits);
	}

	[TestMethod]
	public void PlanToSpaces_WhitespaceOnlyLine_IsPlanned()
	{
		Assert.AreEqual(
			new TextIncrementalEdit(new TextRange(2, 1), "    "),
			IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot("a\n\t\nb"), 4, IndentationConversionOptions.Default).Edits.Single()
		);
	}

	[TestMethod]
	public void Plans_LeaveATabAfterTheFirstCharacter()
	{
		var snapshot = new StringTextSnapshot("\tprint(\"a\tb\")\t-- note");

		IReadOnlyList<TextIncrementalEdit> edits = IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits;

		Assert.AreEqual(new TextIncrementalEdit(new TextRange(0, 1), "    "), edits.Single());
	}

	[TestMethod]
	public void Plans_RejectBadArguments()
	{
		var snapshot = new StringTextSnapshot("a");

		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanToSpaces(null!, 4, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanToTabs(null!, 4, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanResize(null!, 2, 4, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationConversionPlanner.PlanToSpaces(snapshot, 0, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationConversionPlanner.PlanToTabs(snapshot, 1001, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationConversionPlanner.PlanResize(snapshot, 0, 4, IndentationConversionOptions.Default).Edits);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationConversionPlanner.PlanResize(snapshot, 2, 1001, IndentationConversionOptions.Default).Edits);
	}
}
