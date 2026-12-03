using System.Globalization;

namespace Nickelony.Toolkit.EditorGroups.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void EditorSplitDirectionValues_AreStable() =>
		AssertPinnedValues((EditorSplitDirection.Right, 1), (EditorSplitDirection.Down, 2), (EditorSplitDirection.Left, 3), (EditorSplitDirection.Up, 4));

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
