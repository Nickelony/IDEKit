using System.Globalization;
using Nickelony.Toolkit.NativeIcons.Platform;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void IconTargetKindValues_AreStable()
	{
		AssertPinnedValues(
			(IconTargetKind.WindowsExecutable, 0),
			(IconTargetKind.WindowsIconFile, 1),
			(IconTargetKind.MacOSBundle, 2),
			(IconTargetKind.MacOSIconFile, 3),
			(IconTargetKind.LinuxIconTheme, 4)
		);
	}

	[TestMethod]
	public void IconTargetOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(IconTargetOutcome.Unknown, 0),
			(IconTargetOutcome.Written, 1),
			(IconTargetOutcome.WrittenWithMissingSizes, 2),
			(IconTargetOutcome.NoImages, 3),
			(IconTargetOutcome.TargetNotFound, 4),
			(IconTargetOutcome.NotAnExecutable, 5),
			(IconTargetOutcome.NoResourceSection, 6),
			(IconTargetOutcome.InfoPlistMissing, 7),
			(IconTargetOutcome.BinaryPropertyList, 8),
			(IconTargetOutcome.UnsupportedPropertyList, 9),
			(IconTargetOutcome.Failed, 10),
			(IconTargetOutcome.Canceled, 11),
			(IconTargetOutcome.UnsupportedExecutable, 12)
		);
	}

	[TestMethod]
	public void FileIconOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileIconOutcome.Unknown, 0),
			(FileIconOutcome.Found, 1),
			(FileIconOutcome.FoundVector, 2),
			(FileIconOutcome.NotFound, 3),
			(FileIconOutcome.NoIcon, 4),
			(FileIconOutcome.Unsupported, 5),
			(FileIconOutcome.Failed, 6)
		);
	}

	[TestMethod]
	public void FileIconSizeKindValues_AreStable() =>
		AssertPinnedValues((FileIconSizeKind.Small, 0), (FileIconSizeKind.Large, 1), (FileIconSizeKind.ExtraLarge, 2), (FileIconSizeKind.Jumbo, 3));

	[TestMethod]
	public void IconInstallOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(IconInstallOutcome.Unknown, 0),
			(IconInstallOutcome.Installed, 1),
			(IconInstallOutcome.NothingToInstall, 2),
			(IconInstallOutcome.Unsupported, 3),
			(IconInstallOutcome.Failed, 4),
			(IconInstallOutcome.Canceled, 5)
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
