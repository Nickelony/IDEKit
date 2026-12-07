using Nickelony.CodeKit.Editor.Diagnostics;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Overview;
using static Nickelony.CodeKit.Editor.Tests.EnumValueTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CommentVocabularyValues_AreStable()
	{
		AssertPinnedValues((CommentKind.Line, 0), (CommentKind.Block, 1));

		AssertPinnedValues(
			(StringLiteralStyles.None, 0),
			(StringLiteralStyles.DoubleQuoted, 1),
			(StringLiteralStyles.SingleQuoted, 2),
			(StringLiteralStyles.BacktickQuoted, 4),
			(StringLiteralStyles.TripleDoubleQuoted, 8),
			(StringLiteralStyles.TripleSingleQuoted, 16),
			(StringLiteralStyles.LongBracketQuoted, 32),
			(StringLiteralStyles.VerbatimDoubleQuoted, 64)
		);

		AssertPinnedValues((LineCommentActionKind.Comment, 0), (LineCommentActionKind.Uncomment, 1), (LineCommentActionKind.Toggle, 2));
	}

	[TestMethod]
	public void DiffVocabularyValues_AreStable()
	{
		AssertPinnedValues((DiffHighlightKind.Removed, 0), (DiffHighlightKind.Added, 1));
		AssertPinnedValues((InlineDiffLineKind.Unchanged, 0), (InlineDiffLineKind.Removed, 1), (InlineDiffLineKind.Added, 2));

		AssertPinnedValues((MergeSide.Base, 0), (MergeSide.Current, 1), (MergeSide.Incoming, 2));

		AssertPinnedValues(
			(MergeResolution.AcceptCurrent, 0),
			(MergeResolution.AcceptIncoming, 1),
			(MergeResolution.AcceptBoth, 2),
			(MergeResolution.Ignore, 3)
		);

		AssertPinnedValues(
			(MergeConflictState.Unresolved, 0),
			(MergeConflictState.Current, 1),
			(MergeConflictState.Incoming, 2),
			(MergeConflictState.Both, 3),
			(MergeConflictState.Ignored, 4),
			(MergeConflictState.Edited, 5)
		);
	}

	[TestMethod]
	public void MinimapModeValues_AreStable()
	{
		AssertPinnedValues((MinimapVisibilityMode.Automatic, 0), (MinimapVisibilityMode.Always, 1));
		AssertPinnedValues((MinimapSideMode.Right, 0), (MinimapSideMode.Left, 1));
		AssertPinnedValues((MinimapSizeMode.Proportional, 0), (MinimapSizeMode.Fill, 1), (MinimapSizeMode.Fit, 2));
		AssertPinnedValues((MinimapSliderVisibilityMode.Always, 0), (MinimapSliderVisibilityMode.MouseOver, 1));
	}

	[TestMethod]
	public void CharacterMarkKindValues_AreStable() =>
		AssertPinnedValues((CharacterMarkKind.BidirectionalControl, 0), (CharacterMarkKind.Invisible, 1), (CharacterMarkKind.NoBreakSpace, 2));

	[TestMethod]
	public void FindFailureKindValues_AreStable()
	{
		AssertPinnedValues(
			(FindFailureKind.None, 0),
			(FindFailureKind.InvalidPattern, 1),
			(FindFailureKind.TimedOut, 2),
			(FindFailureKind.ResultTooLarge, 3)
		);
	}

	[TestMethod]
	public void LineEditVocabularyValues_AreStable()
	{
		AssertPinnedValues((LineReplacementSelectionMode.Collapse, 0), (LineReplacementSelectionMode.Select, 1));
		AssertPinnedValues((LineScrollingMode.ScrollToLine, 0), (LineScrollingMode.LeaveUnchanged, 1));
	}

	[TestMethod]
	public void LineEditingVocabularyValues_AreStable()
	{
		AssertPinnedValues(
			(LineEditKind.DuplicateLinesUp, 0),
			(LineEditKind.DuplicateLinesDown, 1),
			(LineEditKind.MoveLinesUp, 2),
			(LineEditKind.MoveLinesDown, 3),
			(LineEditKind.JoinLines, 4),
			(LineEditKind.DeleteLines, 5),
			(LineEditKind.InsertLineBelow, 6),
			(LineEditKind.InsertLineAbove, 7),
			(LineEditKind.DeleteToLineEnd, 8),
			(LineEditKind.ToggleCase, 9),
			(LineEditKind.SortLinesAscending, 10),
			(LineEditKind.SortLinesDescending, 11),
			(LineEditKind.ReverseLines, 12),
			(LineEditKind.RemoveDuplicateLines, 13),
			(LineEditKind.TrimTrailingWhitespace, 14),
			(LineEditKind.ConvertToTitleCase, 15),
			(LineEditKind.ConvertToCamelCase, 16),
			(LineEditKind.ConvertToSnakeCase, 17),
			(LineEditKind.ConvertToKebabCase, 18),
			(LineEditKind.TransposeCharacters, 19),
			(LineEditKind.TransposeWords, 20)
		);
	}

	[TestMethod]
	public void IndentationVocabularyValues_AreStable()
	{
		AssertPinnedValues(
			(EnterActionKind.None, 0),
			(EnterActionKind.Indent, 1),
			(EnterActionKind.IndentOutdent, 2),
			(EnterActionKind.Outdent, 3),
			(EnterActionKind.LeaveUnchanged, 4)
		);

		AssertPinnedValues((IndentationCaretMode.Anchored, 0), (IndentationCaretMode.VisualColumn, 1));
		AssertPinnedValues((UnderlineShapeKind.Squiggle, 0), (UnderlineShapeKind.Straight, 1));
	}

	[TestMethod]
	public void AutoClosingVocabularyValues_AreStable()
	{
		AssertPinnedValues(
			(AutoClosingActionKind.None, 0),
			(AutoClosingActionKind.InsertClosingText, 1),
			(AutoClosingActionKind.SkipExistingClosingText, 2)
		);

		AssertPinnedValues((AutoClosingPairKind.Bracket, 0), (AutoClosingPairKind.Quote, 1));

		AssertPinnedValues((AutoClosingTrackingMode.TrackedOnly, 0), (AutoClosingTrackingMode.Always, 1), (AutoClosingTrackingMode.Never, 2));

		AssertPinnedValues(
			(AutoClosingSurroundMode.LanguageDefined, 0),
			(AutoClosingSurroundMode.Quotes, 1),
			(AutoClosingSurroundMode.Brackets, 2),
			(AutoClosingSurroundMode.Never, 3)
		);
	}

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or (for non-flags enums) a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Value(member), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
