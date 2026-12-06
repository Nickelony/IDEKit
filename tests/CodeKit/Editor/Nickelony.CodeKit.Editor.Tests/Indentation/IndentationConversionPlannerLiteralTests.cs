using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Covers the conversion of indentation that leaves the lines of a literal alone and refuses a conversion
/// that could change a block, so the whitespace inside a multi-line string is never rewritten.
/// </summary>
[TestClass]
public sealed class IndentationConversionPlannerLiteralTests
{
	// Lines 3 and 4 begin inside the long string.
	private const string TabIndented = "function f()\n\tlocal s = [[\n\t\tinside\n\t]]\n\treturn s\nend\n";
	private const string SpaceIndented = "function f()\n    local s = [[\n        inside\n    ]]\n    return s\nend\n";

	private static readonly IndentationConversionOptions s_stringLines = new()
	{
		LiteralLineNumbers = new HashSet<int> { 3, 4 },
	};

	private static readonly IReadOnlySet<string> s_pythonBlockWords = new HashSet<string> { "if", "def", "for", "while", "class" };

	private static string Apply(string text, IReadOnlyList<TextIncrementalEdit> edits)
	{
		var builder = new System.Text.StringBuilder(text);

		foreach (TextIncrementalEdit edit in edits.OrderByDescending(edit => edit.Range.Offset))
			builder.Remove(edit.Range.Offset, edit.Range.Length).Insert(edit.Range.Offset, edit.NewText);

		return builder.ToString();
	}

	[TestMethod]
	public void PlanToSpaces_LiteralLineNumbers_KeepTheirTabsAndAreCounted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot(TabIndented), 4, s_stringLines);

		Assert.AreEqual("function f()\n    local s = [[\n\t\tinside\n\t]]\n    return s\nend\n", Apply(TabIndented, plan.Edits));
		Assert.AreEqual(2, plan.KeptLineCount);
		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanToTabs_LiteralLineNumbers_KeepTheirSpacesAndAreCounted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToTabs(new StringTextSnapshot(SpaceIndented), 4, s_stringLines);

		Assert.AreEqual("function f()\n\tlocal s = [[\n        inside\n    ]]\n\treturn s\nend\n", Apply(SpaceIndented, plan.Edits));
		Assert.AreEqual(2, plan.KeptLineCount);
	}

	[TestMethod]
	public void PlanResize_LiteralLineNumbers_KeepTheirIndentationAndAreCounted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanResize(
			snapshot: new StringTextSnapshot(SpaceIndented),
			currentSize: 4,
			newSize: 2,
			options: s_stringLines
		);

		Assert.AreEqual("function f()\n  local s = [[\n        inside\n    ]]\n  return s\nend\n", Apply(SpaceIndented, plan.Edits));
		Assert.AreEqual(2, plan.KeptLineCount);
	}

	[TestMethod]
	public void Plans_LiteralLineThatTheConversionWouldNotChange_IsNotCounted()
	{
		// Line 3 holds no tab, so converting to spaces would leave it alone anyway.
		const string text = "a\n\tb\n    c\n";

		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot(text),
			4,
			new IndentationConversionOptions { LiteralLineNumbers = new HashSet<int> { 3 } }
		);

		Assert.AreEqual(0, plan.KeptLineCount);
		Assert.HasCount(1, plan.Edits);
	}

	[TestMethod]
	public void Plans_DefaultOptions_GiveWhatThePlansWithoutOptionsGive()
	{
		const string text = "function f()\n    if x then\n\t\tprint(\"a\tb\")\n  \t  end\n\n    \n\t\nend\n   x\n";
		var snapshot = new StringTextSnapshot(text);

		Assert.AreSequenceEqual(
			IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits,
			IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).Edits
		);

		Assert.AreSequenceEqual(
			IndentationConversionPlanner.PlanToTabs(snapshot, 4, IndentationConversionOptions.Default).Edits,
			IndentationConversionPlanner.PlanToTabs(snapshot, 4, IndentationConversionOptions.Default).Edits
		);

		Assert.AreSequenceEqual(
			IndentationConversionPlanner.PlanResize(snapshot, 2, 3, IndentationConversionOptions.Default).Edits,
			IndentationConversionPlanner.PlanResize(snapshot, currentSize: 2, newSize: 3, options: IndentationConversionOptions.Default).Edits
		);

		Assert.AreEqual(0, IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).KeptLineCount);
	}

	[TestMethod]
	public void PlanToSpaces_LiteralLineNumbersOutsideTheText_MatchNoLine()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot(TabIndented),
			4,

			new IndentationConversionOptions
			{
				LiteralLineNumbers = new HashSet<int> { 0, 99 },
			}
		);

		Assert.AreEqual(0, plan.KeptLineCount);
		Assert.AreEqual(IndentationConversionPlanner.PlanToSpaces(new StringTextSnapshot(TabIndented), 4, IndentationConversionOptions.Default).Edits.Count, plan.Edits.Count);
	}

	[TestMethod]
	public void PlanToSpaces_TabAfterASpaceInALanguageWhoseBlocksAreIndentation_IsRefusedWithTheLine()
	{
		// The reader counts the tab as eight columns and the editor as four, so the two order this line differently.
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot("def f():\n    \tx = 1\n"),
			4,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.IsTrue(plan.IsRefused);
		Assert.AreEqual(2, plan.BlockAtRiskLineNumber);
		Assert.IsEmpty(plan.Edits);
		Assert.AreEqual(0, plan.KeptLineCount);
	}

	[TestMethod]
	public void PlanToSpaces_TabsAloneInALanguageWhoseBlocksAreIndentation_AreConverted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot("if x:\n\ty = 1\n"),
			4,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.IsFalse(plan.IsRefused);
		Assert.HasCount(1, plan.Edits);
	}

	[TestMethod]
	public void PlanToSpaces_TabWiderThanTheReadersInALanguageWhoseBlocksAreIndentation_IsRefused()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot("if x:\n\ty = 1\n"),
			16,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.AreEqual(2, plan.BlockAtRiskLineNumber);
	}

	[TestMethod]
	public void PlanToSpaces_TabAfterASpaceWhereTheEditorsTabIsTheReadersWidth_IsConverted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot("def f():\n    \tx = 1\n"),
			8,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void PlanToTabs_BlockOpenedAtAPartOfALevel_IsRefusedWithTheLine()
	{
		// Six spaces are a level and a half, which tabs cannot write, and the line opens a block.
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToTabs(
			new StringTextSnapshot("if x:\n      if y:\n            z = 1\n"),
			4,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.AreEqual(2, plan.BlockAtRiskLineNumber);
		Assert.IsEmpty(plan.Edits);
	}

	[TestMethod]
	public void PlanToTabs_StatementAtAPartOfALevel_IsConverted()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToTabs(
			new StringTextSnapshot("if x:\n      y = 1\n"),
			4,
			new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.IsFalse(plan.IsRefused);
		Assert.HasCount(1, plan.Edits);
	}

	[TestMethod]
	public void Plans_WithoutBlockWords_RefuseNothing()
	{
		var snapshot = new StringTextSnapshot("if x:\n      if y:\n    \tz = 1\n");

		Assert.IsFalse(IndentationConversionPlanner.PlanToTabs(snapshot, 4, IndentationConversionOptions.Default).IsRefused);
		Assert.IsFalse(IndentationConversionPlanner.PlanToSpaces(snapshot, 4, IndentationConversionOptions.Default).IsRefused);
	}

	[TestMethod]
	public void Plans_LiteralLineInTheWayOfABlock_IsNoBlocksAndIsKept()
	{
		// The line is the text of a string, so what its whitespace looks like says nothing about a block.
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanToSpaces(
			new StringTextSnapshot("def f():\n    \tx = 1\n"),
			4,

			new IndentationConversionOptions
			{
				BlockWords = s_pythonBlockWords,
				LiteralLineNumbers = new HashSet<int> { 2 },
			}
		);

		Assert.IsFalse(plan.IsRefused);
		Assert.AreEqual(1, plan.KeptLineCount);
		Assert.IsEmpty(plan.Edits);
	}

	[TestMethod]
	public void PlanResize_WithBlockWords_NeverRefuses()
	{
		IndentationConversionPlan plan = IndentationConversionPlanner.PlanResize(
			snapshot: new StringTextSnapshot("if x:\n      if y:\n"),
			currentSize: 2,
			newSize: 4,
			options: new IndentationConversionOptions { BlockWords = s_pythonBlockWords }
		);

		Assert.IsFalse(plan.IsRefused);
	}

	[TestMethod]
	public void Plans_NullArguments_Throw()
	{
		var snapshot = new StringTextSnapshot("a\n");

		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanToSpaces(snapshot, 4, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanToTabs(snapshot, 4, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanResize(snapshot, currentSize: 4, newSize: 2, options: null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationConversionPlanner.PlanToSpaces(null!, 4, IndentationConversionOptions.Default));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationConversionPlanner.PlanToSpaces(snapshot, 0, IndentationConversionOptions.Default));
	}

	[TestMethod]
	public void Options_NullLiteralLineNumbers_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new IndentationConversionOptions { LiteralLineNumbers = null! });
}
