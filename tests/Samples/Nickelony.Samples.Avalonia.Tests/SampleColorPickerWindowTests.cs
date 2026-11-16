using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>Covers the layout of the color picker window, whose labels share a column of fixed width.</summary>
[TestClass]
public sealed class SampleColorPickerWindowTests
{
	[TestMethod]
	public async Task TheLabelsOfTheLeftColumn_WrapInsteadOfRunningUnderThePicker()
	{
		await SampleTestHost.RunAsync(() =>
		{
			var window = new SampleColorPickerWindow();

			window.Show();

			try
			{
				window.Measure(Size.Infinity);

				TextBlock[] labels =
				[
					.. window
						.GetLogicalDescendants()
						.OfType<TextBlock>()
						.Where(block => block.Text?.StartsWith("A ", StringComparison.Ordinal) == true),
				];

				Assert.HasCount(2, labels);

				foreach (TextBlock label in labels)
				{
					// A label that does not wrap reports the width of the column and is clipped there, so the wrap is what keeps the whole text.
					Assert.AreEqual(TextWrapping.Wrap, label.TextWrapping, label.Text);
					Assert.IsLessThanOrEqualTo(240, label.DesiredSize.Width, label.Text);
				}
			}
			finally
			{
				window.Close();
			}

			return Task.CompletedTask;
		});
	}
}
