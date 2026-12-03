using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Covers how the go to line mode reads its text and clamps it to a document.</summary>
[TestClass]
public sealed class GoToLinePlannerTests
{
	private static GoToLinePlan? Plan(string query, int lineCount = 50, int lineLength = 20) =>
		GoToLinePlanner.Plan(query, lineCount, _ => lineLength);

	[TestMethod]
	public void Plan_ALine_PutsTheCaretAtTheStartOfTheLine() => Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 1, HasColumn: false), Plan("12"));

	[TestMethod]
	public void Plan_ALineAndAColumn_NamesBoth() => Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 5, HasColumn: true), Plan("12:5"));

	[TestMethod]
	public void Plan_WhitespaceAroundTheNumbers_IsIgnored() => Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 5, HasColumn: true), Plan("  12 : 5  "));

	[TestMethod]
	public void Plan_AnEmptyColumn_IsNoColumn()
	{
		Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 1, HasColumn: false), Plan("12:"));
		Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 1, HasColumn: false), Plan("12: "));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("abc")]
	[DataRow("12x")]
	[DataRow("1:2:3")]
	[DataRow(":5")]
	[DataRow("12:x")]
	[DataRow("+3")]
	[DataRow("-")]
	[DataRow("3:-1")]
	[DataRow("1.5")]
	[DataRow("1 2")]
	public void Plan_TextThatIsNoPosition_ReturnsNull(string query) => Assert.IsNull(Plan(query));

	[TestMethod]
	[DataRow("12,5")]
	[DataRow("12#5")]
	[DataRow("12 , 5")]
	public void Plan_ACommaOrAHashBetweenTheNumbers_ReadsAsTheColonDoes(string query) =>
		Assert.AreEqual(new GoToLinePlan(12, ColumnNumber: 5, HasColumn: true), Plan(query));

	[TestMethod]
	[DataRow("-1", 50)]
	[DataRow("-3", 48)]
	[DataRow("-50", 1)]
	[DataRow("-51", 1)]
	[DataRow("-99999999999999999999", 1)]
	[DataRow("-0", 1)]
	public void Plan_ANegativeLine_CountsFromTheEndAndClampsToTheFirstLine(string query, int expectedLine) =>
		Assert.AreEqual(expectedLine, Plan(query)!.Value.LineNumber);

	[TestMethod]
	public void Plan_ANegativeLineAndAColumn_ClampsTheColumnToTheResolvedLine()
	{
		List<int> asked = [];

		GoToLinePlan plan = GoToLinePlanner
			.Plan(
				"-2:99",
				lineCount: 50,

				getLineLength: line =>
				{
					asked.Add(line);
					return 6;
				}
			)!
			.Value;

		Assert.AreEqual(new GoToLinePlan(49, ColumnNumber: 7, HasColumn: true), plan);
		Assert.AreSequenceEqual([49], asked);
	}

	[TestMethod]
	public void Plan_ALineBeyondTheDocument_ClampsToTheLastLine()
	{
		Assert.AreEqual(50, Plan("999")!.Value.LineNumber);
		Assert.AreEqual(50, Plan("51")!.Value.LineNumber);
		Assert.AreEqual(50, Plan("50")!.Value.LineNumber);
	}

	[TestMethod]
	public void Plan_LineZero_ClampsToTheFirstLine() => Assert.AreEqual(1, Plan("0")!.Value.LineNumber);

	[TestMethod]
	public void Plan_AColumnBeyondTheLine_ClampsToTheColumnAfterTheLastCharacter()
	{
		GoToLinePlan plan = Plan("3:999", lineLength: 7)!.Value;

		Assert.AreEqual(3, plan.LineNumber);
		Assert.AreEqual(8, plan.ColumnNumber);
		Assert.IsTrue(plan.HasColumn);
	}

	[TestMethod]
	public void Plan_ColumnZero_ClampsToTheFirstColumn() => Assert.AreEqual(1, Plan("3:0")!.Value.ColumnNumber);

	[TestMethod]
	public void Plan_AColumnOnAnEmptyLine_ClampsToTheOnlyColumn() => Assert.AreEqual(1, Plan("3:9", lineLength: 0)!.Value.ColumnNumber);

	[TestMethod]
	public void Plan_NumbersTooLargeForAnInteger_ClampToTheEnd()
	{
		GoToLinePlan plan = Plan("99999999999999999999:99999999999999999999", lineLength: 4)!.Value;

		Assert.AreEqual(50, plan.LineNumber);
		Assert.AreEqual(5, plan.ColumnNumber);
	}

	[TestMethod]
	public void Plan_AColumn_AsksForTheLengthOfTheClampedLineOnly()
	{
		List<int> asked = [];

		GoToLinePlanner.Plan(
			"999:4",
			lineCount: 50,

			getLineLength: line =>
			{
				asked.Add(line);
				return 10;
			}
		);

		GoToLinePlanner.Plan(
			"7",
			lineCount: 50,

			getLineLength: line =>
			{
				asked.Add(line);
				return 10;
			}
		);

		Assert.AreSequenceEqual([50], asked);
	}
}
