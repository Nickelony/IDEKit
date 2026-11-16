namespace Nickelony.Toolkit.Theming.Avalonia.Tests;

/// <summary>
/// Covers the reduced-motion source: the system setting is the default answer, and the override of the host replaces
/// it and raises the event.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class MotionPreferenceTests
{
	[TestMethod]
	public void AreAnimationsEnabled_WithoutAnOverride_IsTheSystemSettingOrTrueWhereThereIsNone()
	{
		MotionPreference.AreAnimationsEnabledOverride = null;

		bool expected = !OperatingSystem.IsWindows() || MotionPreferenceInterop.ReadClientAreaAnimation();

		Assert.AreEqual(expected, MotionPreference.AreAnimationsEnabled);
	}

	[TestMethod]
	public void AreAnimationsEnabled_WithAnOverride_IsTheOverride()
	{
		try
		{
			MotionPreference.AreAnimationsEnabledOverride = false;
			Assert.IsFalse(MotionPreference.AreAnimationsEnabled);

			MotionPreference.AreAnimationsEnabledOverride = true;
			Assert.IsTrue(MotionPreference.AreAnimationsEnabled);
		}
		finally
		{
			MotionPreference.AreAnimationsEnabledOverride = null;
		}
	}

	[TestMethod]
	public void Changed_WhenTheOverrideChangesTheAnswer_IsRaisedOnce()
	{
		int count = 0;
		void handler(object? _1, EventArgs _2) => count++;

		MotionPreference.AreAnimationsEnabledOverride = true;
		MotionPreference.Changed += handler;

		try
		{
			MotionPreference.AreAnimationsEnabledOverride = false;
			MotionPreference.AreAnimationsEnabledOverride = false;
		}
		finally
		{
			MotionPreference.Changed -= handler;
			MotionPreference.AreAnimationsEnabledOverride = null;
		}

		Assert.AreEqual(1, count);
	}

	[TestMethod]
	public void Changed_WhenTheOverrideRepeatsTheAnswerOfTheSystem_IsNotRaised()
	{
		int count = 0;
		void handler(object? _1, EventArgs _2) => count++;

		MotionPreference.AreAnimationsEnabledOverride = null;

		bool system = MotionPreference.AreAnimationsEnabled;

		MotionPreference.Changed += handler;

		try
		{
			MotionPreference.AreAnimationsEnabledOverride = system;
		}
		finally
		{
			MotionPreference.Changed -= handler;
			MotionPreference.AreAnimationsEnabledOverride = null;
		}

		Assert.AreEqual(0, count);
	}
}
