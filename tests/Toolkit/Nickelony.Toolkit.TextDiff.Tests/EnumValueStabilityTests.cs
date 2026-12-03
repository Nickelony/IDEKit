using System.Globalization;

namespace Nickelony.Toolkit.TextDiff.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void InlineDiffModeValues_AreStable() => AssertPinnedValues((InlineDiffMode.Word, 0), (InlineDiffMode.Character, 1));

	[TestMethod]
	public void LineComparisonModeValues_AreStable()
	{
		AssertPinnedValues(
			(LineComparisonMode.Exact, 0),
			(LineComparisonMode.IgnoreLineTerminators, 1),
			(LineComparisonMode.IgnoreTrailingWhitespace, 2),
			(LineComparisonMode.IgnoreSurroundingWhitespace, 3),
			(LineComparisonMode.IgnoreAllWhitespace, 4)
		);
	}

	[TestMethod]
	public void MergeDecisionKindValues_AreStable() =>
		AssertPinnedValues((MergeDecisionKind.Current, 0), (MergeDecisionKind.Incoming, 1), (MergeDecisionKind.Both, 2), (MergeDecisionKind.Edited, 3));

	[TestMethod]
	public void MergeSegmentKindValues_AreStable()
	{
		AssertPinnedValues(
			(MergeSegmentKind.Unchanged, 0),
			(MergeSegmentKind.ChangedByCurrent, 1),
			(MergeSegmentKind.ChangedByIncoming, 2),
			(MergeSegmentKind.ChangedByBoth, 3),
			(MergeSegmentKind.Conflict, 4)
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
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
