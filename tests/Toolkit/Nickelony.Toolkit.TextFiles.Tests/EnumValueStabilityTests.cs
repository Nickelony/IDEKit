using System.Globalization;

namespace Nickelony.Toolkit.TextFiles.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CharsetKindValues_AreStable()
	{
		AssertPinnedValues(
			(CharsetKind.Latin1, 0),
			(CharsetKind.Utf8, 1),
			(CharsetKind.Utf8Bom, 2),
			(CharsetKind.Utf16BigEndian, 3),
			(CharsetKind.Utf16LittleEndian, 4)
		);
	}

	[TestMethod]
	public void IndentStyleValues_AreStable() => AssertPinnedValues((IndentStyle.Spaces, 0), (IndentStyle.Tabs, 1));

	[TestMethod]
	public void LineTerminatorStyleValues_AreStable()
	{
		AssertPinnedValues(
			(LineTerminatorStyle.CrLf, 0),
			(LineTerminatorStyle.Lf, 1),
			(LineTerminatorStyle.Cr, 2),
			(LineTerminatorStyle.Mixed, 3),
			(LineTerminatorStyle.None, 4)
		);
	}

	[TestMethod]
	public void LineTerminatorModeValues_AreStable() => AssertPinnedValues((LineTerminatorMode.Standard, 0), (LineTerminatorMode.Unicode, 1));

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
