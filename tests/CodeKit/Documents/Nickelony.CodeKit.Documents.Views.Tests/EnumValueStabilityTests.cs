using System.Globalization;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.CodeKit.Documents.Views.Review;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void DocumentViewSynchronizationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentViewSynchronizationOutcome.Unknown, 0),
			(DocumentViewSynchronizationOutcome.Synchronized, 1),
			(DocumentViewSynchronizationOutcome.Blocked, 2),
			(DocumentViewSynchronizationOutcome.Unsynchronized, 3),
			(DocumentViewSynchronizationOutcome.Canceled, 4)
		);
	}

	[TestMethod]
	public void ResourceOperationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(ResourceOperationOutcome.Unknown, 0),
			(ResourceOperationOutcome.Applied, 1),
			(ResourceOperationOutcome.Ignored, 2),
			(ResourceOperationOutcome.Failed, 3)
		);
	}

	[TestMethod]
	public void WorkspaceEditConfirmationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(WorkspaceEditConfirmationOutcome.Unknown, 0),
			(WorkspaceEditConfirmationOutcome.NotRequired, 1),
			(WorkspaceEditConfirmationOutcome.Accepted, 2),
			(WorkspaceEditConfirmationOutcome.Declined, 3),
			(WorkspaceEditConfirmationOutcome.NoHook, 4),
			(WorkspaceEditConfirmationOutcome.Canceled, 5)
		);
	}

	[TestMethod]
	public void ChangeReviewOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(ChangeReviewOutcome.Unknown, 0),
			(ChangeReviewOutcome.Completed, 1),
			(ChangeReviewOutcome.Rebased, 2),
			(ChangeReviewOutcome.Blocked, 3),
			(ChangeReviewOutcome.UnknownHunk, 4),
			(ChangeReviewOutcome.UnknownDocument, 5),
			(ChangeReviewOutcome.Failed, 6),
			(ChangeReviewOutcome.Canceled, 7),
			(ChangeReviewOutcome.DocumentClosed, 8)
		);
	}

	[TestMethod]
	public void EditorSplitKindValues_AreStable() =>
		AssertPinnedValues((EditorSplitKind.Right, 1), (EditorSplitKind.Down, 2), (EditorSplitKind.Left, 3), (EditorSplitKind.Up, 4));

	[TestMethod]
	public void EditorSplitOrientationValues_AreStable() => AssertPinnedValues((EditorSplitOrientation.Columns, 1), (EditorSplitOrientation.Rows, 2));

	[TestMethod]
	public void EditorTabCloseOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(EditorTabCloseOutcome.Unknown, 0),
			(EditorTabCloseOutcome.Closed, 1),
			(EditorTabCloseOutcome.Declined, 2),
			(EditorTabCloseOutcome.Canceled, 3)
		);
	}

	[TestMethod]
	public void EditorTabCloseDecisionValues_AreStable() => AssertPinnedValues((EditorTabCloseDecision.Keep, 0), (EditorTabCloseDecision.Close, 1));

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or a duplicated numeric value all fail the test.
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
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");
			Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
