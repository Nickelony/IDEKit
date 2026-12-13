using System.Globalization;

namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void FileChangeKindValues_AreStable() =>
		AssertPinnedValues((FileChangeKind.Created, 1), (FileChangeKind.Changed, 2), (FileChangeKind.Deleted, 3), (FileChangeKind.Renamed, 4));

	[TestMethod]
	public void FileWatcherStartOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileWatcherStartOutcome.Unknown, 0),
			(FileWatcherStartOutcome.Started, 1),
			(FileWatcherStartOutcome.AlreadyRunning, 2),
			(FileWatcherStartOutcome.Disposed, 3),
			(FileWatcherStartOutcome.RootUnavailable, 4),
			(FileWatcherStartOutcome.Failed, 5)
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
