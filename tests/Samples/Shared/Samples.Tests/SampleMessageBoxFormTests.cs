#if AVALONIA
using Avalonia.Automation;
using Avalonia.Controls;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Controls;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the form that the sign-in box of the sample holds.</summary>
[STATestClass]
public sealed class SampleMessageBoxFormTests
{
	[TestMethod]
	public void EachFieldOfTheForm_IsLabeledByItsCaption_SoAutomationReadsItsName()
	{
		var form = new Grid();
		var userName = new TextBox();
		var password = new TextBox();

		SampleMessageBoxes.AddRow(form, row: 0, label: "User name", field: userName);
		SampleMessageBoxes.AddRow(form, row: 1, label: "Password", field: password);

		Assert.AreEqual("User name", ((TextBlock)AutomationProperties.GetLabeledBy(userName)!).Text);
		Assert.AreEqual("Password", ((TextBlock)AutomationProperties.GetLabeledBy(password)!).Text);
	}
}
