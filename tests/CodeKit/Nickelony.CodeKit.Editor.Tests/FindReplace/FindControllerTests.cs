namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class FindControllerTests
{
	private static FindController Create(string text, string find, bool matchCase = false, bool wholeWord = false, bool regex = false)
	{
		var controller = new FindController { Text = text };

		controller.Query = new FindQuery(Text: find, matchCase, MatchWholeWord: wholeWord, UseRegex: regex);

		return controller;
	}

	[TestMethod]
	public void Matches_ListsEveryMatchInTextOrder()
	{
		FindController controller = Create("one two one", "one");

		Assert.AreSequenceEqual([new TextRange(0, 3), new TextRange(8, 3)], controller.Matches);
		Assert.AreEqual(-1, controller.CurrentIndex);
	}

	[TestMethod]
	public void Matches_IgnoreCaseUnlessTheQueryMatchesCase()
	{
		Assert.HasCount(2, Create("Ab ab", "ab").Matches);
		Assert.HasCount(1, Create("Ab ab", "ab", matchCase: true).Matches);
	}

	[TestMethod]
	public void Matches_WholeWord_LeavesOutMatchesInsideAWord() =>
		Assert.AreSequenceEqual([new TextRange(5, 3)], Create("cats cat", "cat", wholeWord: true).Matches);

	[TestMethod]
	public void Matches_LiteralQuery_TreatsRegexCharactersAsText()
	{
		Assert.HasCount(1, Create("a.b axb", "a.b").Matches);
		Assert.HasCount(2, Create("a.b axb", "a.b", regex: true).Matches);
	}

	[TestMethod]
	public void Matches_CaretAndDollarAnchors_MatchAtEachLine()
	{
		Assert.AreSequenceEqual([new TextRange(0, 3), new TextRange(4, 3), new TextRange(8, 3)], Create("foo\nfoo\nfoo\n", "^foo", regex: true).Matches);
		Assert.AreSequenceEqual([new TextRange(0, 3), new TextRange(4, 3), new TextRange(8, 3)], Create("foo\nfoo\nfoo\n", "foo$", regex: true).Matches);
		Assert.AreSequenceEqual([new TextRange(0, 3), new TextRange(5, 3), new TextRange(10, 3)], Create("foo\r\nfoo\r\nfoo\r\n", "foo$", regex: true).Matches);
	}

	[TestMethod]
	public void GetReplaceAllEdits_LineAnchorsOverLfAndCrlfText_BracketTheMatchesOfEachLine()
	{
		foreach ((string text, string pattern, string bracketed) in TestLineAnchors.All)
		{
			FindController controller = Create(text, find: pattern, matchCase: true, regex: true);

			string replaced = text;

			foreach (TextIncrementalEdit edit in controller.GetReplaceAllEdits("[$0]").Reverse())
				replaced = string.Concat(replaced.AsSpan(0, edit.Range.Offset), edit.NewText, replaced.AsSpan(edit.Range.EndOffset));

			Assert.AreEqual(bracketed, replaced, $"pattern {pattern}");
		}
	}

	[TestMethod]
	public void MoveToNext_WrapsFromTheLastMatchToTheFirst()
	{
		FindController controller = Create("a b a b", "a");

		Assert.AreEqual(new TextRange(0, 1), controller.MoveToNext(new TextRange(0, 0)));
		Assert.AreEqual(new TextRange(4, 1), controller.MoveToNext(new TextRange(0, 1)));
		Assert.AreEqual(new TextRange(0, 1), controller.MoveToNext(new TextRange(4, 1)));
		Assert.AreEqual(0, controller.CurrentIndex);
	}

	[TestMethod]
	public void MoveToPrevious_WrapsFromTheFirstMatchToTheLast()
	{
		FindController controller = Create("a b a b", "a");

		Assert.AreEqual(new TextRange(4, 1), controller.MoveToPrevious(new TextRange(0, 1)));
		Assert.AreEqual(new TextRange(0, 1), controller.MoveToPrevious(new TextRange(4, 1)));
		Assert.AreEqual(new TextRange(4, 1), controller.MoveToPrevious(new TextRange(7, 0)));
	}

	[TestMethod]
	public void MoveToNext_OnAZeroWidthMatchAtTheCaret_LeavesItBehind()
	{
		FindController controller = Create("ab", "^|$", regex: true);

		Assert.AreEqual(new TextRange(0, 0), controller.MoveToNext(new TextRange(0, 0)));
		Assert.AreEqual(new TextRange(2, 0), controller.MoveToNext(new TextRange(0, 0)));
		Assert.AreEqual(new TextRange(0, 0), controller.MoveToNext(new TextRange(2, 0)));
	}

	[TestMethod]
	public void MoveTo_WithNoMatch_ReturnsNullAndClearsTheCurrentMatch()
	{
		FindController controller = Create("abc", "x");

		Assert.IsNull(controller.MoveToNext(new TextRange(0, 0)));
		Assert.IsNull(controller.MoveToPrevious(new TextRange(0, 0)));
		Assert.IsNull(controller.MoveToNearest(1));
		Assert.IsNull(controller.CurrentMatch);
	}

	[TestMethod]
	public void MoveToNearest_TakesTheFirstMatchFromTheOffsetAndWrapsPastTheLast()
	{
		FindController controller = Create("a b a b", "a");

		Assert.AreEqual(new TextRange(4, 1), controller.MoveToNearest(1));
		Assert.AreEqual(new TextRange(0, 1), controller.MoveToNearest(5));
	}

	[TestMethod]
	public void UpdateSelection_MarksTheMatchTheSelectionCoversAndClearsOtherwise()
	{
		FindController controller = Create("a b a", "a");

		controller.UpdateSelection(new TextRange(4, 1));

		Assert.AreEqual(1, controller.CurrentIndex);

		controller.UpdateSelection(new TextRange(4, 0));

		Assert.AreEqual(-1, controller.CurrentIndex);
	}

	[TestMethod]
	public void Scope_LimitsMatchesToTheRangeAndWrapsInsideIt()
	{
		FindController controller = Create("a a a a", "a");

		controller.Scope = new TextRange(2, 3);

		Assert.AreSequenceEqual([new TextRange(2, 1), new TextRange(4, 1)], controller.Matches);
		Assert.AreEqual(new TextRange(2, 1), controller.MoveToNext(new TextRange(4, 1)));
		Assert.AreEqual(new TextRange(4, 1), controller.MoveToPrevious(new TextRange(2, 1)));

		controller.Scope = null;

		Assert.HasCount(4, controller.Matches);
	}

	[TestMethod]
	public void Scope_DoesNotListAMatchThatCrossesItsEnd()
	{
		FindController controller = Create("abab", "ab");

		controller.Scope = new TextRange(0, 3);

		Assert.AreSequenceEqual([new TextRange(0, 2)], controller.Matches);
	}

	[TestMethod]
	public void Text_KeepsTheCurrentMatchWhenAMatchStillStartsThere()
	{
		FindController controller = Create("a a", "a");

		controller.MoveToNext(new TextRange(0, 1));
		controller.Text = "a a a";

		Assert.AreEqual(1, controller.CurrentIndex);

		controller.Text = "b b";

		Assert.AreEqual(-1, controller.CurrentIndex);
	}

	[TestMethod]
	public void Changed_IsRaisedOncePerChange()
	{
		var controller = new FindController();
		int raised = 0;

		controller.Changed += (_, _) => raised++;

		controller.Text = "a a";
		controller.Query = new FindQuery("a");

		controller.MoveToNext(new TextRange(0, 0));

		Assert.AreEqual(3, raised);
	}

	[TestMethod]
	public void Query_WithAMalformedPattern_ReportsTheFailureInsteadOfThrowing()
	{
		FindController controller = Create("abc", "(", regex: true);

		Assert.AreEqual(FindFailureKind.InvalidPattern, controller.FailureKind);
		Assert.IsNotNull(controller.FailureMessage);
		Assert.IsEmpty(controller.Matches);
		Assert.IsNull(controller.MoveToNext(new TextRange(0, 0)));
		Assert.IsEmpty(controller.GetReplaceAllEdits(string.Empty));

		controller.Query = new FindQuery("a");

		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
		Assert.IsNull(controller.FailureMessage);
	}

	[TestMethod]
	public void Query_WithARunawayPattern_ReportsATimeoutInsteadOfThrowing()
	{
		var controller = new FindController { Text = new string('a', 40) + "b", MatchTimeout = TimeSpan.FromMilliseconds(20) };

		controller.Query = new FindQuery("(a+)+$", UseRegex: true);

		Assert.AreEqual(FindFailureKind.TimedOut, controller.FailureKind);
		Assert.IsEmpty(controller.Matches);
	}

	[TestMethod]
	public void Query_WithNoText_IsRejected() => Assert.ThrowsExactly<ArgumentNullException>(() => new FindController().Query = default);

	[TestMethod]
	public void Matches_PastTheBound_AreListedUpToTheBoundAndReported()
	{
		int bound = FindController.MaxMatchCount;
		FindController controller = Create(new string('a', bound + 5), "a");

		Assert.HasCount(bound, controller.Matches);
		Assert.IsTrue(controller.HasMoreMatches);
		Assert.HasCount(bound + 5, controller.GetReplaceAllEdits(string.Empty));
	}

	[TestMethod]
	public void GetReplaceCurrentEdit_ReplacesOnlyTheCurrentMatch()
	{
		FindController controller = Create("a b a", "a");

		Assert.IsNull(controller.GetReplaceCurrentEdit("xy"));

		controller.MoveToNext(new TextRange(1, 0));

		Assert.AreEqual(new TextIncrementalEdit(new TextRange(4, 1), "xy"), controller.GetReplaceCurrentEdit("xy"));
	}

	[TestMethod]
	public void GetReplaceAllEdits_BuildsOneEditPerMatchInsideTheScope()
	{
		FindController controller = Create("a a a", "a");

		controller.Scope = new TextRange(2, 3);

		Assert.AreSequenceEqual(
			[new TextIncrementalEdit(new TextRange(2, 1), "b"), new TextIncrementalEdit(new TextRange(4, 1), "b")],
			controller.GetReplaceAllEdits("b")
		);
	}

	[TestMethod]
	public void GetReplaceAllEdits_InARegexQuery_ExpandsGroupsAndTakesTheReplacementLiterallyOtherwise()
	{
		FindController regex = Create("k=1 j=2", @"(\w)=(\d)", regex: true);

		Assert.AreSequenceEqual(["1:k", "2:j"], regex.GetReplaceAllEdits("$2:$1").Select(edit => edit.NewText));

		FindController literal = Create("a", "a");

		Assert.AreEqual("$1", literal.GetReplaceAllEdits("$1")[0].NewText);
	}

	[TestMethod]
	public void GetReplaceAllEdits_WithPreserveCase_FollowsTheCaseOfEachMatch()
	{
		FindController controller = Create("foo Foo FOO", "foo");

		Assert.AreSequenceEqual(["bar", "Bar", "BAR"], controller.GetReplaceAllEdits("bar", preserveCase: true).Select(edit => edit.NewText));
		Assert.AreSequenceEqual(["bar", "bar", "bar"], controller.GetReplaceAllEdits("bar").Select(edit => edit.NewText));
	}

	[TestMethod]
	public void GetReplaceCurrentEdit_WithPreserveCase_FollowsTheCaseOfTheCurrentMatch()
	{
		FindController controller = Create("foo Foo", "foo");

		controller.MoveToNext(new TextRange(3, 0));

		Assert.AreEqual("Bar", controller.GetReplaceCurrentEdit("bar", preserveCase: true)?.NewText);
		Assert.AreEqual("bar", controller.GetReplaceCurrentEdit("bar")?.NewText);
	}

	[TestMethod]
	public void GetReplaceEdits_ANullReplacement_Throws()
	{
		FindController controller = Create("a", "a");

		Assert.ThrowsExactly<ArgumentNullException>(() => controller.GetReplaceCurrentEdit(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => controller.GetReplaceAllEdits(null!));
	}

	[TestMethod]
	public void GetReplaceAllEdits_PreparesAsOneBatchThatReplacesEveryMatch()
	{
		FindController controller = Create("one two one", "one");

		PreparedTextEdits prepared = TextEditKernel.Prepare(new StringTextSnapshot("one two one"), controller.GetReplaceAllEdits("1")).Edits;

		Assert.AreEqual("1 two 1", prepared.ApplyTo("one two one"));
	}
}
