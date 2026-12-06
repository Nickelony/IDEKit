using System.Collections.Concurrent;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.FindPattern;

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
		Assert.AreSequenceEqual(
			[new TextRange(0, 3), new TextRange(4, 3), new TextRange(8, 3)],
			Create("foo\nfoo\nfoo\n", "^foo", regex: true).Matches
		);

		Assert.AreSequenceEqual(
			[new TextRange(0, 3), new TextRange(4, 3), new TextRange(8, 3)],
			Create("foo\nfoo\nfoo\n", "foo$", regex: true).Matches
		);

		Assert.AreSequenceEqual(
			[new TextRange(0, 3), new TextRange(5, 3), new TextRange(10, 3)],
			Create("foo\r\nfoo\r\nfoo\r\n", "foo$", regex: true).Matches
		);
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
	public void HandleSelectionChanged_MarksTheMatchTheSelectionCoversAndClearsOtherwise()
	{
		FindController controller = Create("a b a", "a");

		controller.HandleSelectionChanged(new TextRange(4, 1));

		Assert.AreEqual(1, controller.CurrentIndex);

		controller.HandleSelectionChanged(new TextRange(4, 0));

		Assert.AreEqual(-1, controller.CurrentIndex);
	}

	[TestMethod]
	public void ScopeRange_LimitsMatchesToTheRangeAndWrapsInsideIt()
	{
		FindController controller = Create("a a a a", "a");

		controller.ScopeRange = new TextRange(2, 3);

		Assert.AreSequenceEqual([new TextRange(2, 1), new TextRange(4, 1)], controller.Matches);
		Assert.AreEqual(new TextRange(2, 1), controller.MoveToNext(new TextRange(4, 1)));
		Assert.AreEqual(new TextRange(4, 1), controller.MoveToPrevious(new TextRange(2, 1)));

		controller.ScopeRange = null;

		Assert.HasCount(4, controller.Matches);
	}

	[TestMethod]
	public void ScopeRange_DoesNotListAMatchThatCrossesItsEnd()
	{
		FindController controller = Create("abab", "ab");

		controller.ScopeRange = new TextRange(0, 3);

		Assert.AreSequenceEqual([new TextRange(0, 2)], controller.Matches);
	}

	[TestMethod]
	public void SetText_AssignsTheTextAndTheRangeAndEvaluatesOnce()
	{
		FindController controller = Create("a a a a", "a");

		int raised = 0;

		controller.Changed += (_, _) => raised++;
		controller.SetText("a a a a a", new TextRange(4, 5));

		Assert.AreEqual(1, raised);
		Assert.AreEqual("a a a a a", controller.Text);
		Assert.AreEqual(new TextRange(4, 5), controller.ScopeRange);
		Assert.AreSequenceEqual([new TextRange(4, 1), new TextRange(6, 1), new TextRange(8, 1)], controller.Matches);
	}

	[TestMethod]
	public void SetText_TheValuesThatAreAssigned_ChangesNothingAndRaisesNothing()
	{
		FindController controller = Create("a a", "a");

		controller.SetText("a a", new TextRange(0, 3));

		int raised = 0;

		controller.Changed += (_, _) => raised++;
		controller.SetText("a a", new TextRange(0, 3));

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void SetText_ANullText_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FindController().SetText(null!, scopeRange: null));

	[TestMethod]
	public void Dispose_EndsABackgroundSearch()
	{
		var dispatcher = new QueuedDispatcher();
		var controller = new FindController(dispatcher) { MatchBudget = TimeSpan.FromMilliseconds(5), Text = s_slowText };

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);

		Assert.IsTrue(controller.IsSearching);

		controller.Dispose();

		Assert.IsFalse(controller.IsSearching);

		dispatcher.RunAll();

		Assert.IsEmpty(controller.Matches);
	}

	[TestMethod]
	public void Dispose_LaterEvaluationsDoNothing()
	{
		FindController controller = Create("a a", "a");

		int raised = 0;

		controller.Dispose();
		controller.Dispose();

		controller.Changed += (_, _) => raised++;
		controller.Query = new FindQuery("x");
		controller.SetText("b b b", scopeRange: null);

		Assert.AreEqual(0, raised);
		Assert.AreEqual("b b b", controller.Text);
		Assert.IsEmpty(controller.Matches);
		Assert.AreEqual(-1, controller.CurrentIndex);
	}

	[TestMethod]
	public void Dispose_TheMovesAndTheReplaceMembersReturnTheirEmptyDefaultAndRaiseNothing()
	{
		FindController controller = Create("aaaa xx", "xx");

		Assert.AreEqual(new TextRange(5, 2), controller.MoveToNext(new TextRange(0, 0)));

		controller.Dispose();

		// A teardown handler of the host assigns a shorter text before a command reaches the controller.
		controller.Text = "ab";

		int raised = 0;

		controller.Changed += (_, _) => raised++;

		Assert.IsNull(controller.MoveToNext(new TextRange(0, 0)));
		Assert.IsNull(controller.MoveToPrevious(new TextRange(0, 0)));
		Assert.IsNull(controller.MoveToNearest(0));
		Assert.IsFalse(controller.HasNext(new TextRange(0, 0)));
		Assert.IsFalse(controller.HasPrevious(new TextRange(2, 0)));
		Assert.IsNull(controller.GetReplaceCurrentEdit("y"));
		Assert.IsEmpty(controller.GetReplaceAllEdits("y"));

		controller.HandleSelectionChanged(new TextRange(0, 0));

		Assert.AreEqual(0, raised);
		Assert.IsEmpty(controller.Matches);
		Assert.IsNull(controller.CurrentMatch);
		Assert.ThrowsExactly<ArgumentNullException>(() => controller.GetReplaceCurrentEdit(null!));
	}

	[TestMethod]
	public void FailureKind_AnInvalidPattern_LeavesNoMatchesAndStaysUntilTheNextEvaluation()
	{
		FindController controller = Create("a a", "(", regex: true);

		Assert.AreEqual(FindFailureKind.InvalidPattern, controller.FailureKind);
		Assert.IsEmpty(controller.Matches);

		Assert.IsEmpty(controller.GetReplaceAllEdits("x"));
		Assert.AreEqual(FindFailureKind.InvalidPattern, controller.FailureKind);

		controller.Query = new FindQuery("a");

		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
		Assert.HasCount(2, controller.Matches);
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
		int bound = FindController.MaxMatches;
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
	public void GetReplaceAllEdits_BuildsOneEditPerMatchInsideTheScopeRange()
	{
		FindController controller = Create("a a a", "a");

		controller.ScopeRange = new TextRange(2, 3);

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
	public void GetReplaceAllEdits_WithPreserveCase_AppliesTheRuleOfReplacementCase()
	{
		string[] matches = ["foo", "Foo", "FOO", "fOo", "1_2"];

		FindController controller = Create(string.Join(' ', matches), @"\S+", regex: true);

		Assert.AreSequenceEqual(
			matches.Select(match => ReplacementCase.Apply(match, "Bar")),
			controller.GetReplaceAllEdits("Bar", preserveCase: true).Select(edit => edit.NewText)
		);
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

	// Backtracks for about as long as 2^22 steps take before its first alternative fails, so a search with a budget of a few milliseconds runs past it,
	// and then finds the d at the end through the second alternative.
	private const string SlowPattern = "(?:(a+)+c)|d";

	private static readonly string s_slowText = new string('a', 22) + "b d";

	// A search that must finish runs under a cap that a loaded machine cannot reach, so only a budget of a few milliseconds sends it to the background.
	private static readonly TimeSpan s_finishCap = TimeSpan.FromMinutes(1);

	[TestMethod]
	public void GetReplaceAllEdits_ALineFeedPattern_ReplacesAWholeCrlfSoNoLoneCharacterRemains()
	{
		FindController controller = Create("a\r\nb\nc", @"\n", regex: true);

		string replaced = TextEditKernel.Prepare(new StringTextSnapshot("a\r\nb\nc"), controller.GetReplaceAllEdits(" ")).Edits.ApplyTo("a\r\nb\nc");

		Assert.AreEqual("a b c", replaced);
	}

	[TestMethod]
	public void Matches_AMatchThatCouldEndBetweenTheCrAndTheLf_EndsBeforeTheCr() =>
		Assert.AreSequenceEqual([new TextRange(0, 2), new TextRange(4, 2)], Create("ab\r\ncd", ".+", regex: true).Matches);

	[TestMethod]
	public void MatchBudget_AndTheTimeout_RejectANonPositiveTime()
	{
		var controller = new FindController();

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => controller.MatchBudget = TimeSpan.Zero);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => controller.MatchTimeout = TimeSpan.FromSeconds(-1));
		Assert.AreEqual(TimeSpan.FromMilliseconds(250), controller.MatchBudget);
		Assert.AreEqual(TimeSpan.FromSeconds(5), controller.MatchTimeout);
	}

	[TestMethod]
	public void Query_WithoutADispatcher_SearchesOnTheCallingThreadWhateverTheBudget()
	{
		var controller = new FindController { MatchBudget = TimeSpan.FromMilliseconds(5), Text = s_slowText };

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);

		Assert.IsFalse(controller.IsSearching);
		Assert.AreSequenceEqual([new TextRange(s_slowText.Length - 1, 1)], controller.Matches);
	}

	[TestMethod]
	public void Query_ASearchPastTheBudget_ContinuesInTheBackgroundAndEndsOnTheDispatcher()
	{
		var dispatcher = new QueuedDispatcher();

		var controller = new FindController(dispatcher)
		{
			MatchBudget = TimeSpan.FromMilliseconds(5),
			MatchTimeout = s_finishCap,
			Text = s_slowText,
		};

		int raised = 0;

		controller.Changed += (_, _) => raised++;
		controller.Query = new FindQuery(SlowPattern, UseRegex: true);

		Assert.IsTrue(controller.IsSearching);
		Assert.IsEmpty(controller.Matches);
		Assert.AreEqual(1, raised);

		dispatcher.RunNext();

		Assert.IsFalse(controller.IsSearching);
		Assert.AreSequenceEqual([new TextRange(s_slowText.Length - 1, 1)], controller.Matches);
		Assert.AreEqual(2, raised);
		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
	}

	[TestMethod]
	public void Query_AFastSearchOnADispatcher_EndsOnTheCallingThreadAtOnce()
	{
		var dispatcher = new QueuedDispatcher();
		var controller = new FindController(dispatcher) { MatchBudget = TimeSpan.FromSeconds(4), Text = "one two one" };

		controller.Query = new FindQuery("one");

		Assert.IsFalse(controller.IsSearching);
		Assert.HasCount(2, controller.Matches);
		Assert.AreEqual(0, dispatcher.PendingCount);
	}

	[TestMethod]
	public void Query_AChangeOfTheTextWhileSearching_StartsTheSearchAgainOverTheNewText()
	{
		var dispatcher = new QueuedDispatcher();

		var controller = new FindController(dispatcher)
		{
			MatchBudget = TimeSpan.FromMilliseconds(5),
			MatchTimeout = s_finishCap,
			Text = s_slowText,
		};

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);
		controller.Text = s_slowText + " d";

		Assert.IsTrue(controller.IsSearching);

		dispatcher.RunUntil(() => !controller.IsSearching);

		Assert.IsFalse(controller.IsSearching);
		Assert.HasCount(2, controller.Matches);
	}

	[TestMethod]
	public void Query_AChangeWhileSearching_EndsTheSearchThatRunsAndTheLateResultIsDropped()
	{
		var dispatcher = new QueuedDispatcher();
		var controller = new FindController(dispatcher) { MatchBudget = TimeSpan.FromMilliseconds(5), Text = s_slowText };

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);
		controller.Query = new FindQuery("b");

		Assert.IsFalse(controller.IsSearching);

		dispatcher.RunAll();

		Assert.AreSequenceEqual([new TextRange(22, 1)], controller.Matches);
	}

	[TestMethod]
	public void Query_ChangedToTheEmptyQueryWhileSearching_ClearsTheSearch()
	{
		var dispatcher = new QueuedDispatcher();
		var controller = new FindController(dispatcher) { MatchBudget = TimeSpan.FromMilliseconds(5), Text = s_slowText };

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);
		controller.Query = FindQuery.Empty;

		Assert.IsFalse(controller.IsSearching);

		dispatcher.RunAll();

		Assert.IsEmpty(controller.Matches);
		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
	}

	[TestMethod]
	public void Query_ARunawayPatternInTheBackground_ReportsATimeoutAtTheCap()
	{
		var dispatcher = new QueuedDispatcher();

		var controller = new FindController(dispatcher)
		{
			MatchBudget = TimeSpan.FromMilliseconds(10),
			MatchTimeout = TimeSpan.FromMilliseconds(300),
			Text = new string('a', 40) + "b",
		};

		controller.Query = new FindQuery("(a+)+$", UseRegex: true);

		Assert.IsTrue(controller.IsSearching);

		dispatcher.RunNext();

		Assert.IsFalse(controller.IsSearching);
		Assert.AreEqual(FindFailureKind.TimedOut, controller.FailureKind);
		Assert.IsEmpty(controller.Matches);
	}

	[TestMethod]
	public void Query_ABudgetNotShorterThanTheCap_NeverMovesTheSearchToTheBackground()
	{
		var dispatcher = new QueuedDispatcher();

		var controller = new FindController(dispatcher)
		{
			MatchBudget = TimeSpan.FromSeconds(1),
			MatchTimeout = TimeSpan.FromMilliseconds(20),
			Text = new string('a', 40) + "b",
		};

		controller.Query = new FindQuery("(a+)+$", UseRegex: true);

		Assert.IsFalse(controller.IsSearching);
		Assert.AreEqual(FindFailureKind.TimedOut, controller.FailureKind);
		Assert.AreEqual(0, dispatcher.PendingCount);
	}

	[TestMethod]
	public void Query_AnInvalidPatternWithAShortBudget_ReportsItWithoutASearchInTheBackground()
	{
		var dispatcher = new QueuedDispatcher();
		var controller = new FindController(dispatcher) { MatchBudget = TimeSpan.FromMilliseconds(5), Text = "a" };

		controller.Query = new FindQuery("(", UseRegex: true);

		Assert.IsFalse(controller.IsSearching);
		Assert.AreEqual(FindFailureKind.InvalidPattern, controller.FailureKind);
	}

	[TestMethod]
	public void GetReplaceAllEdits_WhileASearchRuns_ReturnsNothing()
	{
		var dispatcher = new QueuedDispatcher();

		var controller = new FindController(dispatcher)
		{
			MatchBudget = TimeSpan.FromMilliseconds(5),
			MatchTimeout = s_finishCap,
			Text = s_slowText,
		};

		controller.Query = new FindQuery(SlowPattern, UseRegex: true);

		Assert.IsEmpty(controller.GetReplaceAllEdits("b"));

		dispatcher.RunUntil(() => !controller.IsSearching);

		Assert.HasCount(1, controller.GetReplaceAllEdits("b"));
	}

	[TestMethod]
	public void GetReplaceAllEdits_PastTheSizeBound_IsRefusedWithAReasonAndLeavesTheMatches()
	{
		FindController controller = Create(new string('a', 50_000), "a");

		controller.MoveToNext(new TextRange(0, 0));

		IReadOnlyList<TextIncrementalEdit> edits = controller.GetReplaceAllEdits(new string('b', 2_100));

		Assert.IsEmpty(edits);
		Assert.AreEqual(FindFailureKind.ResultTooLarge, controller.FailureKind);
		Assert.Contains("longer than", controller.FailureMessage!);
		Assert.HasCount(FindController.MaxMatches, controller.Matches);

		// The refusal poisons nothing else: the current match still replaces.
		Assert.AreEqual(new TextIncrementalEdit(new TextRange(0, 1), "x"), controller.GetReplaceCurrentEdit("x"));
	}

	[TestMethod]
	public void GetReplaceAllEdits_JustUnderTheSizeBound_ReplacesEveryMatch()
	{
		FindController controller = Create(new string('a', 50_000), "a");

		Assert.HasCount(50_000, controller.GetReplaceAllEdits(new string('b', 1_999)));
		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
	}

	[TestMethod]
	public void GetReplaceAllEdits_ARefusalIsClearedByTheNextChange()
	{
		FindController controller = Create(new string('a', 50_000), "a");

		controller.GetReplaceAllEdits(new string('b', 2_100));
		controller.Query = new FindQuery("aa");

		Assert.AreEqual(FindFailureKind.None, controller.FailureKind);
		Assert.IsNull(controller.FailureMessage);
	}

	[TestMethod]
	public void MaxReplaceResultCharacters_IsOneHundredMillionCharacters() => Assert.AreEqual(100_000_000L, FindController.MaxReplaceResultCharacters);

	// A dispatcher that keeps what is posted to it, so a test decides when the end of a background search arrives.
	private sealed class QueuedDispatcher : IUiDispatcher
	{
		private readonly BlockingCollection<Action> _posted = [];

		public int PendingCount => _posted.Count;

		public bool CheckAccess() => true;

		public void VerifyAccess() { }

		public void Invoke(Action callback) => callback();

		public TResult Invoke<TResult>(Func<TResult> callback) => callback();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
				return Task.FromCanceled(cancellationToken);

			callback();
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _posted.Add(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();

		// Waits for the next posted callback and runs it on the calling thread.
		public void RunNext()
		{
			Assert.IsTrue(_posted.TryTake(out Action? callback, TestPolling.DefaultTimeout), "No callback was posted.");
			callback();
		}

		// Runs the posted callbacks, waiting for each, until the condition holds. A search that a change ended may or may not post a
		// stale result first, so the loop ends on the controller's state and not on a count of callbacks.
		public void RunUntil(Func<bool> condition)
		{
			while (!condition())
				RunNext();
		}

		// Runs the callbacks that the running searches post, until none arrives for a while; use it only where a callback may never
		// come, so the wait is an absence window that cannot fail from load.
		public void RunAll()
		{
			while (_posted.TryTake(out Action? callback, TimeSpan.FromMilliseconds(1500)))
				callback();
		}
	}
}
