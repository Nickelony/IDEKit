using System.Globalization;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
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
	public void WorkspaceEditApplyOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(WorkspaceEditApplyOutcome.Unknown, 0),
			(WorkspaceEditApplyOutcome.Applied, 1),
			(WorkspaceEditApplyOutcome.NotConfirmed, 2),
			(WorkspaceEditApplyOutcome.PlanRefused, 3),
			(WorkspaceEditApplyOutcome.ResourceOperationFailed, 4),
			(WorkspaceEditApplyOutcome.PartiallyApplied, 5),
			(WorkspaceEditApplyOutcome.Canceled, 6)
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
			(ChangeReviewOutcome.HunkNotFound, 4),
			(ChangeReviewOutcome.DocumentNotFound, 5),
			(ChangeReviewOutcome.Failed, 6),
			(ChangeReviewOutcome.Canceled, 7),
			(ChangeReviewOutcome.DocumentClosed, 8)
		);
	}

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
