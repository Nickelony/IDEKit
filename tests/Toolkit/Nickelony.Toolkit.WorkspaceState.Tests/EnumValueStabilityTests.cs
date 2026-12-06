using System.Globalization;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void WorkspaceStateReadOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(WorkspaceStateReadOutcome.Unknown, 0),
			(WorkspaceStateReadOutcome.Read, 1),
			(WorkspaceStateReadOutcome.Missing, 2),
			(WorkspaceStateReadOutcome.Failed, 3),
			(WorkspaceStateReadOutcome.Canceled, 4),
			(WorkspaceStateReadOutcome.Undecodable, 5)
		);
	}

	[TestMethod]
	public void WorkspaceStateWriteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(WorkspaceStateWriteOutcome.Unknown, 0),
			(WorkspaceStateWriteOutcome.Written, 1),
			(WorkspaceStateWriteOutcome.Unchanged, 2),
			(WorkspaceStateWriteOutcome.Failed, 3),
			(WorkspaceStateWriteOutcome.Canceled, 4),
			(WorkspaceStateWriteOutcome.PublishStateUnknown, 5),
			(WorkspaceStateWriteOutcome.Undecodable, 6)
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
