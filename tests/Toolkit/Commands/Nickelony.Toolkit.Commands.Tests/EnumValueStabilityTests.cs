using System.Globalization;

namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CommandKindValues_AreStable() => AssertPinnedValues((CommandKind.Query, 1), (CommandKind.Action, 2), (CommandKind.Interactive, 3));

	[TestMethod]
	public void CommandRunOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(CommandRunOutcome.Unknown, 0),
			(CommandRunOutcome.Completed, 1),
			(CommandRunOutcome.Canceled, 2),
			(CommandRunOutcome.Unavailable, 3),
			(CommandRunOutcome.NotFound, 4),
			(CommandRunOutcome.InvalidArguments, 5),
			(CommandRunOutcome.Failed, 6)
		);
	}

	[TestMethod]
	public void CommandBatchRevertOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(CommandBatchRevertOutcome.None, 0),
			(CommandBatchRevertOutcome.Reverted, 1),
			(CommandBatchRevertOutcome.Refused, 2),
			(CommandBatchRevertOutcome.Incomplete, 3),
			(CommandBatchRevertOutcome.Failed, 4)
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
