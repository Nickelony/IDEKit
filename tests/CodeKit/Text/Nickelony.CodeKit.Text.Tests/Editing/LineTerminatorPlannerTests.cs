using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class LineTerminatorPlannerTests
{
	private static string Apply(string text, IReadOnlyList<TextIncrementalEdit> edits)
	{
		var builder = new System.Text.StringBuilder(text);

		foreach (TextIncrementalEdit edit in edits.OrderByDescending(edit => edit.Range.Offset))
			builder.Remove(edit.Range.Offset, edit.Range.Length).Insert(edit.Range.Offset, edit.NewText);

		return builder.ToString();
	}

	private static IReadOnlyList<TextIncrementalEdit> Plan(string text, LineTerminator terminator) =>
		LineTerminatorPlanner.PlanConversion(new StringTextSnapshot(text), terminator);

	[TestMethod]
	[DataRow("a\nb\r\nc\rd\n", LineTerminator.Lf, "a\nb\nc\nd\n")]
	[DataRow("a\nb\r\nc\rd\n", LineTerminator.CrLf, "a\r\nb\r\nc\r\nd\r\n")]
	[DataRow("a\nb\r\nc\rd\n", LineTerminator.Cr, "a\rb\rc\rd\r")]
	[DataRow("a\r\nb\r\n", LineTerminator.Lf, "a\nb\n")]
	[DataRow("\n\n\n", LineTerminator.CrLf, "\r\n\r\n\r\n")]
	[DataRow("\r\n", LineTerminator.Cr, "\r")]
	[DataRow("a\n", LineTerminator.CrLf, "a\r\n")]
	[DataRow("a\nb", LineTerminator.CrLf, "a\r\nb")]
	public void PlanConversion_AppliedToTheText_GivesEveryTerminatorTheTerminator(string text, LineTerminator terminator, string expected) =>
		Assert.AreEqual(expected, Apply(text, Plan(text, terminator)));

	[TestMethod]
	public void PlanConversion_HasOneEditPerTerminatorOfAnotherKind_AndEachEditNamesOnlyTheTerminator()
	{
		const string text = "a\nbb\r\nccc\rd\r\ne";

		IReadOnlyList<TextIncrementalEdit> edits = Plan(text, LineTerminator.Lf);

		// The LF at 1 stays; the CRLF at 4, the CR at 9 and the CRLF at 11 are replaced.
		Assert.HasCount(3, edits);
		Assert.AreEqual(new TextRange(4, 2), edits[0].Range);
		Assert.AreEqual(new TextRange(9, 1), edits[1].Range);
		Assert.AreEqual(new TextRange(11, 2), edits[2].Range);
		Assert.IsTrue(edits.All(edit => edit.NewText == "\n"));
	}

	[TestMethod]
	[DataRow("", LineTerminator.Lf)]
	[DataRow("no terminator", LineTerminator.CrLf)]
	[DataRow("a\nb\n", LineTerminator.Lf)]
	[DataRow("a\r\nb\r\n", LineTerminator.CrLf)]
	[DataRow("a\rb\r", LineTerminator.Cr)]
	public void PlanConversion_OfTextThatHasTheTerminatorAlready_IsEmpty(string text, LineTerminator terminator) => Assert.IsEmpty(Plan(text, terminator));

	[TestMethod]
	public void PlanConversion_ACrLfIsOneTerminator_NotACrAndAnLf()
	{
		IReadOnlyList<TextIncrementalEdit> edits = Plan("a\r\nb", LineTerminator.Cr);

		Assert.HasCount(1, edits);
		Assert.AreEqual(new TextRange(1, 2), edits[0].Range);
	}

	[TestMethod]
	public void PlanConversion_UndefinedTerminator_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Plan("a\nb", (LineTerminator)42));

	[TestMethod]
	public void PlanConversion_NullSnapshot_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LineTerminatorPlanner.PlanConversion(null!, LineTerminator.Lf));
}
