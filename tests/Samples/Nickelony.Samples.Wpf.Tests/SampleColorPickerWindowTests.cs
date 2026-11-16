using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>Covers the layout of the color picker window, whose labels share a column of fixed width.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SampleColorPickerWindowTests
{
	[TestMethod]
	public void TheLabelsOfTheLeftColumn_WrapInsteadOfRunningUnderThePicker()
	{
		var window = new SampleColorPickerWindow();

		((UIElement)window.Content).Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		TextBlock[] labels = [.. Descendants(window).OfType<TextBlock>().Where(block => block.Text.StartsWith("A ", StringComparison.Ordinal))];

		Assert.HasCount(2, labels);

		foreach (TextBlock label in labels)
		{
			// A label that does not wrap reports the width of the column and is clipped there, so the wrap is what keeps the whole text.
			Assert.AreEqual(TextWrapping.Wrap, label.TextWrapping, label.Text);
			Assert.IsLessThanOrEqualTo(240, label.DesiredSize.Width, label.Text);
		}
	}

	private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
	{
		foreach (object child in LogicalTreeHelper.GetChildren(root))
		{
			if (child is not DependencyObject element)
				continue;

			yield return element;

			foreach (DependencyObject descendant in Descendants(element))
				yield return descendant;
		}
	}
}
