using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.Toolkit.ColorPicker;
using Nickelony.Toolkit.ColorPicker.Wpf;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Samples.Wpf;

/// <summary>
/// Shows the color picker three ways: as a swatch button, as a popup anchored to a rectangle of an element, and as an
/// inline panel.
/// </summary>
/// <remarks>
/// The popup of the swatch button holds the compact picker. The live and the committed colors are reported below.
/// </remarks>
internal sealed class SampleColorPickerWindow : Window
{
	private static readonly string[] s_basicColors =
	[
		"#FF0000",
		"#FF8800",
		"#FFFF00",
		"#00C800",
		"#00FFFF",
		"#0000FF",
		"#8000FF",
		"#FF00FF",
		"#FFFFFF",
		"#808080",
		"#404040",
		"#000000",
		"#80FF0000",
		"#6000A0FF",
	];

	private readonly TextBlock _status = new() { Margin = new Thickness(left: 0, top: 10, right: 0, bottom: 0), TextWrapping = TextWrapping.Wrap };

	private readonly ColorPickerButton _button = new()
	{
		Color = ArgbColor.FromRgb(0xFF, 0x88, 0x00),
		HorizontalAlignment = HorizontalAlignment.Left,
	};

	private readonly ColorPicker _inline = new()
	{
		IsExpanded = true,
		MaxIntensity = 2.0,
		Color = new ArgbColor(A: 0x90, R: 0x20, G: 0x90, B: 0xE0),
	};

	private readonly Border _anchorBar = new()
	{
		Width = 220,
		Height = 30,
		BorderThickness = new Thickness(1),
	};

	private readonly Border _anchorSwatch = new()
	{
		Width = 28,
		Height = 20,
		HorizontalAlignment = HorizontalAlignment.Right,
		Margin = new Thickness(4),
	};

	internal SampleColorPickerWindow()
	{
		Title = "Color picker";
		SizeToContent = SizeToContent.WidthAndHeight;
		ResizeMode = ResizeMode.NoResize;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		var anchoredPopup = new ColorPickerPopup(_anchorBar);

		anchoredPopup.Picker.Color = ArgbColor.FromRgb(0x10, 0xB0, 0x60);

		Closed += (_, _) => anchoredPopup.Dispose();

		_anchorBar.BorderBrush = Brushes.Gray;

		PaintAnchor(anchoredPopup.Picker.Color);

		foreach (ColorPicker picker in new[] { _button.Picker, _inline, anchoredPopup.Picker })
		{
			picker.Palettes = CreatePalettes();

			picker.LiveColorChanged += (sender, _) => Report("live", (ColorPicker)sender!);
			picker.ColorCommitted += (sender, _) => Report("committed", (ColorPicker)sender!);
			picker.ColorCanceled += (sender, _) => Report("canceled", (ColorPicker)sender!);
		}

		anchoredPopup.Picker.ColorCommitted += (_, _) => PaintAnchor(anchoredPopup.Picker.Color);

		var open = new Button
		{
			Content = "Open at the swatch",
			Margin = new Thickness(left: 0, top: 6, right: 0, bottom: 0),
			HorizontalAlignment = HorizontalAlignment.Left,
		};

		open.Click += (_, _) => anchoredPopup.Open(AnchorRectangle());

		_anchorBar.Child = new Grid
		{
			Children =
			{
				new TextBlock
				{
					Text = "Accent color",
					VerticalAlignment = VerticalAlignment.Center,
					Margin = new Thickness(left: 6, top: 0, right: 0, bottom: 0),
				},

				_anchorSwatch,
			},
		};

		var left = new StackPanel { Width = 240, Margin = new Thickness(right: 14, left: 0, top: 0, bottom: 0) };

		left.Children.Add(new TextBlock { Text = "A swatch button with a compact picker in a popup", TextWrapping = TextWrapping.Wrap });

		left.Children.Add(
			new Border
			{
				Margin = new Thickness(left: 0, top: 4, right: 0, bottom: 14),
				HorizontalAlignment = HorizontalAlignment.Left,
				Child = _button,
			}
		);

		left.Children.Add(new TextBlock { Text = "A popup anchored to the swatch of a rectangle", TextWrapping = TextWrapping.Wrap });

		left.Children.Add(
			new Border
			{
				Margin = new Thickness(left: 0, top: 4, right: 0, bottom: 0),
				HorizontalAlignment = HorizontalAlignment.Left,
				Child = _anchorBar,
			}
		);

		left.Children.Add(open);
		left.Children.Add(_status);

		var layout = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14) };

		layout.Children.Add(left);
		layout.Children.Add(_inline);

		Content = layout;

		Report("opened", _inline);
	}

	private static IReadOnlyList<ColorPalette> CreatePalettes()
	{
		ArgbColor?[] basic = [.. s_basicColors.Select(text => ArgbColor.TryParse(text, out ArgbColor color) ? color : (ArgbColor?)null)];

		return
		[
			new ColorPalette("Basic", basic),
			new ColorPalette("Custom", [ArgbColor.FromRgb(0x33, 0x66, 0x99), null, null, null, null, null, null, null], isEditable: true),
		];
	}

	private void PaintAnchor(ArgbColor color) =>
		_anchorSwatch.Background = new SolidColorBrush(Color.FromArgb(a: color.A, r: color.R, g: color.G, b: color.B));

	// The rectangle of the swatch in the coordinates of the bar, which is what the popup keeps clear.
	private Rect AnchorRectangle()
	{
		Point origin = _anchorSwatch.TranslatePoint(new Point(0, 0), _anchorBar);
		return new Rect(origin, new Size(_anchorSwatch.ActualWidth, _anchorSwatch.ActualHeight));
	}

	private void Report(string what, ColorPicker picker)
	{
		string who =
			picker == _inline ? "inline"
			: picker == _button.Picker ? "button"
			: "anchored";

		_status.Text =
			$"{who} {what}: live {picker.LiveColor.ToHex()} x{picker.LiveIntensity:0.##}, committed {picker.Color.ToHex()} x{picker.Intensity:0.##}";
	}
}
