using System.Windows;
using System.Windows.Controls;
using Nickelony.Toolkit.NumericUpDown.Wpf;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>Covers the numeric field window: its fields, their ranges and the status line that reports a change.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SampleNumericUpDownWindowTests
{
	[TestMethod]
	public void TheWindow_ShowsSixFieldsAndDisablesTheLastOne()
	{
		var window = new SampleNumericUpDownWindow();

		NumericUpDown[] fields = FieldsOf(window);

		Assert.HasCount(6, fields);
		Assert.IsFalse(fields[^1].IsEnabled);
		Assert.IsTrue(fields[..^1].All(field => field.IsEnabled));
	}

	[TestMethod]
	public void TheAngleField_WrapsAndEndsAt359()
	{
		var window = new SampleNumericUpDownWindow();

		NumericUpDown angle = FieldsOf(window)[2];

		angle.Value = angle.Maximum;

		Assert.IsTrue(angle.WrapAround);
		Assert.AreEqual(359.0, angle.Value);
	}

	[TestMethod]
	public void AChangeOfAField_IsReportedBelowTheFields()
	{
		var window = new SampleNumericUpDownWindow();

		NumericUpDown count = FieldsOf(window)[0];

		count.Value = 42.0;

		TextBlock status = ((StackPanel)window.Content).Children.OfType<TextBlock>().Last();

		Assert.AreEqual("Count, 0 to 100: 25 to 42", status.Text);
	}

	private static NumericUpDown[] FieldsOf(SampleNumericUpDownWindow window) =>
		[.. ((Grid)((StackPanel)window.Content).Children[0]).Children.OfType<NumericUpDown>()];
}
