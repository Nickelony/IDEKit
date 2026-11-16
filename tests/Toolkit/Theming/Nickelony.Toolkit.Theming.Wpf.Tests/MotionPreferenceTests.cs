using System.ComponentModel;
using System.Windows;

namespace Nickelony.Toolkit.Theming.Wpf.Tests;

/// <summary>
/// Covers the reduced-motion source: it answers with the system setting and raises its event only for that setting.
/// </summary>
[STATestClass]
public sealed class MotionPreferenceTests
{
	[TestMethod]
	public void AreAnimationsEnabled_IsTheClientAreaAnimationSettingOfTheSystem() =>
		Assert.AreEqual(SystemParameters.ClientAreaAnimation, MotionPreference.AreAnimationsEnabled);

	[TestMethod]
	public void Changed_WhenTheSystemReportsTheAnimationSetting_IsRaised()
	{
		int count = 0;
		void handler(object? _1, EventArgs _2) => count++;

		MotionPreference.Changed += handler;

		try
		{
			MotionPreference.HandleSystemParameterChanged(sender: null, new PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation)));
			MotionPreference.HandleSystemParameterChanged(sender: null, new PropertyChangedEventArgs(propertyName: null));
		}
		finally
		{
			MotionPreference.Changed -= handler;
		}

		Assert.AreEqual(2, count);
	}

	[TestMethod]
	public void Changed_WhenTheSystemReportsAnotherSetting_IsNotRaised()
	{
		int count = 0;
		void handler(object? _1, EventArgs _2) => count++;

		MotionPreference.Changed += handler;

		try
		{
			MotionPreference.HandleSystemParameterChanged(sender: null, new PropertyChangedEventArgs(nameof(SystemParameters.CaretWidth)));
		}
		finally
		{
			MotionPreference.Changed -= handler;
		}

		Assert.AreEqual(0, count);
	}
}
