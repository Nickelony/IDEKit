using System.Globalization;

namespace Nickelony.Toolkit.Subprocess.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void ProcessRunOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(ProcessRunOutcome.Unknown, 0),
			(ProcessRunOutcome.NoProcessHandle, 1),
			(ProcessRunOutcome.CanceledBeforeStart, 2),
			(ProcessRunOutcome.Exited, 3),
			(ProcessRunOutcome.TimedOut, 4),
			(ProcessRunOutcome.Canceled, 5),
			(ProcessRunOutcome.StartFailed, 6)
		);
	}

	[TestMethod]
	public void ChildProcessBindOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(ChildProcessBindOutcome.Unknown, 0),
			(ChildProcessBindOutcome.Bound, 1),
			(ChildProcessBindOutcome.NotGuarded, 2),
			(ChildProcessBindOutcome.Failed, 3)
		);
	}

	[TestMethod]
	public void LoginShellEnvironmentOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(LoginShellEnvironmentOutcome.Unknown, 0),
			(LoginShellEnvironmentOutcome.Read, 1),
			(LoginShellEnvironmentOutcome.NotNeeded, 2),
			(LoginShellEnvironmentOutcome.TimedOut, 3),
			(LoginShellEnvironmentOutcome.Failed, 4),
			(LoginShellEnvironmentOutcome.Canceled, 5)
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
