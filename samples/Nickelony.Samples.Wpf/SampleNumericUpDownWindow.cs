using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Nickelony.Toolkit.NumericUpDown.Wpf;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// Shows the numeric up-down field with a count, an opacity, an angle that wraps, a German price, a field whose wheel steps it
/// without the focus and a disabled field.
/// </summary>
/// <remarks>
/// A press on a field that is not focused and a drag scrubs its value, and a line below the fields reports each change and
/// each scrub. The keyboard alone reaches every field: Tab moves between them, Up and Down step, PageUp and PageDown take
/// the large step, and Enter and Escape commit and revert a typed number.
/// </remarks>
internal sealed class SampleNumericUpDownWindow : Window
{
	private readonly TextBlock _status = new() { Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 0), TextWrapping = TextWrapping.Wrap };

	private int _row;

	internal SampleNumericUpDownWindow()
	{
		Title = "Numeric field";
		SizeToContent = SizeToContent.WidthAndHeight;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		var grid = new Grid { Width = 380 };

		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });

		AddField(grid, "Count, 0 to 100", new NumericUpDown { Minimum = 0.0, Maximum = 100.0, Value = 25.0 });

		AddField(
			grid,
			"Opacity, 0 to 1 in steps of 0.05",
			new NumericUpDown
			{
				Minimum = 0.0,
				Maximum = 1.0,
				Increment = 0.05,
				LargeIncrement = 0.25,
				DecimalPlaces = 2,
				Value = 0.5,
				TextAlignment = TextAlignment.Right,
			}
		);

		AddField(
			grid,
			"Angle, wraps from 359 to 0",
			new NumericUpDown
			{
				Minimum = 0.0,
				Maximum = 359.0,
				LargeIncrement = 15.0,
				WrapAround = true,
				Value = 350.0,
			}
		);

		AddField(
			grid,
			"Price, German text",
			new NumericUpDown
			{
				Minimum = 0.0,
				Maximum = 1000.0,
				Increment = 0.5,
				DecimalPlaces = 2,
				Culture = CultureInfo.GetCultureInfo("de-DE"),
				Value = 19.9,
				TextAlignment = TextAlignment.Right,
			}
		);

		AddField(
			grid,
			"Wheel steps without the focus",
			new NumericUpDown
			{
				Minimum = -50.0,
				Maximum = 50.0,
				RequireFocusForMouseWheel = false,
			}
		);

		AddField(grid, "Disabled", new NumericUpDown { Value = 7.0, IsEnabled = false });

		var layout = new StackPanel { Margin = new Thickness(14) };

		layout.Children.Add(grid);
		layout.Children.Add(
			new TextBlock
			{
				Text = "Drag over a field that is not focused to scrub it. Shift scrubs by the large step and Ctrl by a tenth of the step. The wheel steps a field that has the focus, and the field \"Wheel steps without the focus\" also while the pointer is over it.",
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 0),
			}
		);
		layout.Children.Add(_status);

		Content = layout;

		_status.Text = "Change a field to see its value here.";
	}

	private void ShowChange(string caption, ValueChangedEventArgs change) => _status.Text = $"{caption}: {change.OldValue} to {change.NewValue}";

	private void AddField(Grid grid, string caption, NumericUpDown field)
	{
		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

		var label = new TextBlock
		{
			Text = caption,
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(left: 0, top: 4, right: 8, bottom: 4),
		};

		field.Margin = new Thickness(left: 0, top: 4, right: 0, bottom: 4);

		AutomationProperties.SetName(field, caption);

		Grid.SetRow(label, _row);
		Grid.SetRow(field, _row);
		Grid.SetColumn(field, 1);

		field.ValueChanged += (_, e) => ShowChange(caption, e);
		field.ScrubStarted += (_, _) => _status.Text = $"{caption}: scrub started at {field.Value}";
		field.ScrubCompleted += (_, _) => _status.Text = $"{caption}: scrub ended at {field.Value}";

		grid.Children.Add(label);
		grid.Children.Add(field);

		_row++;
	}
}
