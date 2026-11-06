using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class FoldingPlannerTests
{
	private const string Function = "function f()\n  body\nend\n";

	private static IReadOnlyList<FoldPlan> Plan(string text, params FoldingRange?[] ranges) => FoldingPlanner.Plan(text, ranges);

	private static string[] Folded(string text, IReadOnlyList<FoldPlan> folds) => [.. folds.Select(fold => fold.Range.GetText(text))];

	[TestMethod]
	public void Plan_MapsTheLinesOntoTheOffsetsFromTheEndOfTheFirstLineToTheEndOfTheLast()
	{
		IReadOnlyList<FoldPlan> folds = Plan(Function, new FoldingRange(0, 2));

		FoldPlan fold = Assert.ContainsSingle(folds);

		Assert.AreEqual(TextRange.FromBounds(12, 23), fold.Range);
		Assert.AreEqual("\n  body\nend", fold.Range.GetText(Function));
	}

	[TestMethod]
	public void Plan_ATextWithCrLfTerminators_ExcludesTheTerminatorOfEachBoundaryLine()
	{
		const string Text = "function f()\r\n  body\r\nend\r\n";

		FoldPlan fold = Assert.ContainsSingle(Plan(Text, new FoldingRange(0, 2)));

		Assert.AreEqual("\r\n  body\r\nend", fold.Range.GetText(Text));
	}

	[TestMethod]
	public void Plan_CarriesTheKindAndTheCollapsedText()
	{
		FoldPlan fold = Assert.ContainsSingle(
			Plan(Function, new FoldingRange(0, 2) { Kind = FoldingRangeKind.Imports, CollapsedText = "f..." })
		);

		Assert.AreEqual(FoldingRangeKind.Imports, fold.Kind);
		Assert.AreEqual("f...", fold.CollapsedText);
	}

	[TestMethod]
	public void Plan_NoRangesOrAnEmptyText_YieldNoFolds()
	{
		Assert.IsEmpty(Plan(Function));
		Assert.IsEmpty(Plan(string.Empty, new FoldingRange(0, 3)));
	}

	[TestMethod]
	public void Plan_ARangeThatEndsPastTheLastLine_IsClampedToIt()
	{
		FoldPlan fold = Assert.ContainsSingle(Plan("a\nb\nc", new FoldingRange(0, 40)));
		Assert.AreEqual("\nb\nc", fold.Range.GetText("a\nb\nc"));
	}

	[TestMethod]
	public void Plan_ARangeThatEndsOnTheEmptyLineAfterTheFinalTerminator_ReachesTheEndOfTheText()
	{
		FoldPlan fold = Assert.ContainsSingle(Plan(Function, new FoldingRange(0, 3)));
		Assert.AreEqual(Function.Length, fold.Range.EndOffset);
	}

	[TestMethod]
	public void Plan_ARangeThatStartsPastTheLastLine_IsDropped()
	{
		Assert.IsEmpty(Plan("a\nb\nc", new FoldingRange(3, 9)));
		Assert.IsEmpty(Plan("a\nb\nc", new FoldingRange(40, 41)));
	}

	[TestMethod]
	public void Plan_ARangeClampedToItsStartLine_IsDropped() => Assert.IsEmpty(Plan("a\nb\nc", new FoldingRange(2, 9)));

	[TestMethod]
	public void Plan_ARangeOfOneLineAndANullEntry_AreDropped()
	{
		IReadOnlyList<FoldPlan> folds = Plan(Function, new FoldingRange(1, 1), null, new FoldingRange(0, 2));
		Assert.AreEqual(12, Assert.ContainsSingle(folds).Range.Offset);
	}

	[TestMethod]
	public void Plan_ReturnsTheFoldsInStartOrder_WhateverTheOrderOfTheRanges()
	{
		const string Text = "a\nb\nc\nd\ne\nf\ng";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(4, 6), new FoldingRange(0, 2));

		Assert.AreSequenceEqual([1, 9], [.. folds.Select(fold => fold.Range.Offset)]);
		Assert.AreSequenceEqual(["\nb\nc", "\nf\ng"], Folded(Text, folds));
	}

	[TestMethod]
	public void Plan_NestedRanges_KeepTheOuterBeforeTheInner()
	{
		const string Text = "a\nb\nc\nd\ne";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(1, 3), new FoldingRange(0, 4));

		Assert.AreSequenceEqual(["\nb\nc\nd\ne", "\nc\nd"], Folded(Text, folds));
	}

	[TestMethod]
	public void Plan_ANestedRangeThatEndsOnTheLastLineOfItsParent_IsKept()
	{
		const string Text = "a\nb\nc\nd";
		Assert.HasCount(2, Plan(Text, new FoldingRange(0, 3), new FoldingRange(1, 3)));
	}

	[TestMethod]
	public void Plan_ARangeThatStartsOnTheLineOfAnEarlierOne_IsDroppedAndTheFirstInProviderOrderStays()
	{
		const string Text = "a\nb\nc\nd\ne";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(0, 4) { Kind = FoldingRangeKind.Comment }, new FoldingRange(0, 2));

		Assert.AreEqual(FoldingRangeKind.Comment, Assert.ContainsSingle(folds).Kind);

		folds = Plan(Text, new FoldingRange(0, 2), new FoldingRange(0, 4) { Kind = FoldingRangeKind.Comment });

		Assert.AreEqual(FoldingRangeKind.None, Assert.ContainsSingle(folds).Kind);
	}

	[TestMethod]
	public void Plan_ARangeThatCrossesAnotherOne_IsDropped()
	{
		const string Text = "a\nb\nc\nd\ne\nf";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(0, 3), new FoldingRange(2, 5));

		Assert.AreEqual(TextRange.FromBounds(1, 7), Assert.ContainsSingle(folds).Range);
	}

	[TestMethod]
	public void Plan_ARangeThatStartsOnTheLastLineOfAnotherAndEndsAfterIt_IsDropped()
	{
		const string Text = "a\nb\nc\nd\ne\nf";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(0, 2), new FoldingRange(2, 4));

		Assert.AreEqual(1, Assert.ContainsSingle(folds).Range.Offset);
	}

	[TestMethod]
	public void Plan_SiblingsThatFollowEachOther_AreKept()
	{
		const string Text = "a\nb\nc\nd\ne\nf";

		IReadOnlyList<FoldPlan> folds = Plan(Text, new FoldingRange(0, 1), new FoldingRange(2, 3), new FoldingRange(4, 5));

		Assert.HasCount(3, folds);
	}
}
