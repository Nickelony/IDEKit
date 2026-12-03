using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using DisabledException = System.InvalidOperationException;
using Element = Avalonia.Controls.Control;
using HsvColor = Nickelony.Toolkit.ColorSpaces.HsvColor;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using DisabledException = System.Windows.Automation.ElementNotEnabledException;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what UI Automation sees of the color parts: the slider is a slider with a range value on the scale
/// of its channel that a client reads and sets, and the square is one element whose value text holds the saturation
/// and the value, and which a client reads and sets as one text.
/// </summary>
[STATestClass]
public sealed class ColorAutomationTests
{
	[TestMethod]
	public void TheSlider_IsASliderThatReadsItsChannelOnTheScaleOfTheField()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Hue, Color = new HsvColor(Hue: 120.0, Saturation: 1.0, Value: 1.0) };

		IRangeValueProvider range = RangeOf(slider);

		Assert.AreEqual("Slider", ControlTypeOf(slider));
		Assert.AreEqual(nameof(ColorSlider), ClassNameOf(slider));
		Assert.AreEqual(120.0, range.Value, 1e-9);
		Assert.AreEqual(0.0, range.Minimum);
		Assert.AreEqual(360.0, range.Maximum);
		Assert.AreEqual(3.6, range.SmallChange, 1e-9);
		Assert.AreEqual(36.0, range.LargeChange, 1e-9);
		Assert.IsFalse(range.IsReadOnly);
	}

	[TestMethod]
	[DataRow(ColorChannel.Hue, 360.0)]
	[DataRow(ColorChannel.Saturation, 100.0)]
	[DataRow(ColorChannel.Value, 100.0)]
	[DataRow(ColorChannel.Red, 255.0)]
	[DataRow(ColorChannel.Green, 255.0)]
	[DataRow(ColorChannel.Blue, 255.0)]
	[DataRow(ColorChannel.Alpha, 255.0)]
	public void EachChannel_HasTheScaleOfItsField(ColorChannel channel, double maximum)
	{
		var slider = new ColorSlider { Channel = channel };

		IRangeValueProvider range = RangeOf(slider);

		Assert.AreEqual(0.0, range.Minimum);
		Assert.AreEqual(maximum, range.Maximum);
		Assert.AreEqual(maximum * 0.01, range.SmallChange, 1e-9);
		Assert.AreEqual(maximum * 0.1, range.LargeChange, 1e-9);
	}

	[TestMethod]
	public void SettingTheRangeValue_SetsTheChannel_AndKeepsTheOthers()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Alpha, Color = new HsvColor(Hue: 200.0, Saturation: 0.5, Value: 0.25) };

		int changes = 0;

		slider.ColorChanged += (_, _) => changes++;

		IRangeValueProvider range = RangeOf(slider);

		range.SetValue(51.0);

		Assert.AreEqual(0.2, slider.Color.Alpha, 1e-9);
		Assert.AreEqual(200.0, slider.Color.Hue);
		Assert.AreEqual(0.5, slider.Color.Saturation);
		Assert.AreEqual(0.25, slider.Color.Value);
		Assert.AreEqual(51.0, range.Value, 1e-9);
		Assert.AreEqual(1, changes);

		range.SetValue(255.0);

		Assert.AreEqual(1.0, slider.Color.Alpha);
	}

	[TestMethod]
	public void TheRangeValue_FollowsAChangeOfTheColor()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Saturation, Color = new HsvColor(Hue: 0.0, Saturation: 0.25, Value: 1.0) };

		IRangeValueProvider range = RangeOf(slider);

		Assert.AreEqual(25.0, range.Value, 1e-9);

		slider.Color = slider.Color with { Saturation = 0.8 };

		Assert.AreEqual(80.0, range.Value, 1e-9);
	}

	[TestMethod]
	[DataRow(-1.0)]
	[DataRow(256.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void ARangeValueOutsideTheScale_IsRefusedAndChangesNothing(double value)
	{
		var slider = new ColorSlider { Channel = ColorChannel.Red, Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0) };

		HsvColor before = slider.Color;

		Assert.Throws<ArgumentOutOfRangeException>(() => RangeOf(slider).SetValue(value));
		Assert.AreEqual(before, slider.Color);
	}

	[TestMethod]
	public void ADisabledSlider_IsReadOnlyAndRefusesAValue()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Red, IsEnabled = false };

		IRangeValueProvider range = RangeOf(slider);

		Assert.IsTrue(range.IsReadOnly);
		Assert.Throws<DisabledException>(() => range.SetValue(10.0));
	}

	[TestMethod]
	public void TheSlider_IsNamedByItsChannel_UnlessTheHostNamesIt()
	{
		var slider = new ColorSlider { Channel = ColorChannel.Green };

		Assert.AreEqual("Green", NameOf(slider));

		AutomationProperties.SetName(slider, "Green channel");

		Assert.AreEqual("Green channel", NameOf(slider));
	}

	[TestMethod]
	public void TheSquare_IsOneElementWhoseValueTextHoldsBothAxes()
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 30.0, Saturation: 0.8, Value: 0.55) };

		IValueProvider value = ValueOf(square);

		Assert.AreEqual("Custom", ControlTypeOf(square));
		Assert.AreEqual(nameof(ColorSquare), ClassNameOf(square));
		Assert.AreEqual("Saturation and value", NameOf(square));
		Assert.AreEqual("80%, 55%", value.Value);
		Assert.IsFalse(value.IsReadOnly);
		Assert.IsFalse(HasRangeValue(square), "One number cannot give two axes.");
	}

	[TestMethod]
	[DataRow("40, 20", 0.4, 0.2)]
	[DataRow("50%; 75%", 0.5, 0.75)]
	[DataRow("12.5 100", 0.125, 1.0)]
	[DataRow("0%,0%", 0.0, 0.0)]
	public void SettingTheValueText_SetsBothAxesInOneChange_AndKeepsTheHueAndTheAlpha(string text, double saturation, double value)
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 210.0, Saturation: 1.0, Value: 1.0, Alpha: 0.5) };

		int changes = 0;

		square.ColorChanged += (_, _) => changes++;

		ValueOf(square).SetValue(text);

		Assert.AreEqual(saturation, square.Color.Saturation, 1e-9);
		Assert.AreEqual(value, square.Color.Value, 1e-9);
		Assert.AreEqual(210.0, square.Color.Hue);
		Assert.AreEqual(0.5, square.Color.Alpha);
		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("abc")]
	[DataRow("50")]
	[DataRow("1, 2, 3")]
	[DataRow("101, 5")]
	[DataRow("5, -1")]
	public void AValueTextWithoutTwoPercentages_IsRefusedAndChangesNothing(string text)
	{
		var square = new ColorSquare { Color = new HsvColor(Hue: 10.0, Saturation: 0.3, Value: 0.6) };

		HsvColor before = square.Color;

		Assert.Throws<ArgumentException>(() => ValueOf(square).SetValue(text));
		Assert.AreEqual(before, square.Color);
	}

	[TestMethod]
	public void TheSquareValue_FollowsAnEditOfTheColor()
	{
		var square = new ColorSquare();

		square.Color = square.Color with { Saturation = 0.25, Value = 0.5 };

		Assert.AreEqual("25%, 50%", ValueOf(square).Value);
	}

	[TestMethod]
	public void ADisabledSquare_IsReadOnlyAndRefusesAValue()
	{
		var square = new ColorSquare { IsEnabled = false };

		IValueProvider value = ValueOf(square);

		Assert.IsTrue(value.IsReadOnly);
		Assert.Throws<DisabledException>(() => value.SetValue("10, 10"));
	}

	[TestMethod]
	public void TheDefaultTemplateOfThePicker_NamesEachChannelApartFromItsShortCaption()
	{
		var picker = new ColorPicker { IsAlphaEnabled = true, MaxIntensity = 4.0 };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual("A", picker.Labels.Alpha);
		Assert.AreEqual("Alpha", NameOf(picker.AlphaSliderPart!));
		Assert.AreEqual("Alpha", NameOf(picker.AlphaFieldPart!));
		Assert.AreEqual("Red", NameOf(picker.RedFieldPart!));
		Assert.AreEqual("Green", NameOf(picker.GreenFieldPart!));
		Assert.AreEqual("Blue", NameOf(picker.BlueFieldPart!));
		Assert.AreEqual("Intensity", NameOf(picker.IntensityFieldPart!));
		Assert.AreEqual("Intensity", NameOf(picker.IntensitySliderPart!));
		Assert.AreEqual("Hex", NameOf(picker.HexFieldPart!));
	}

	[TestMethod]
	public void TheDefaultTemplateOfThePicker_NamesTheChannelFieldsFromTheLabelsOfTheHost()
	{
		var picker = new ColorPicker
		{
			IsAlphaEnabled = true,
			Labels = ColorPickerLabels.Default with { RedName = "Rot", GreenName = "Gruen", BlueName = "Blau", AlphaName = "Deckkraft", Red = "Ro" },
		};

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual("Rot", NameOf(picker.RedFieldPart!));
		Assert.AreEqual("Gruen", NameOf(picker.GreenFieldPart!));
		Assert.AreEqual("Blau", NameOf(picker.BlueFieldPart!));
		Assert.AreEqual("Deckkraft", NameOf(picker.AlphaFieldPart!));
		Assert.AreEqual("Deckkraft", NameOf(picker.AlphaSliderPart!));
	}

	[TestMethod]
	public void TheDefaultTemplateOfThePicker_NamesTheSquareAndTheSlidersFromTheLabels()
	{
		var picker = new ColorPicker { Labels = ColorPickerLabels.Default with { SquareName = "Flaeche", HueName = "Farbton", AlphaName = "Deckkraft" } };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual("Flaeche", NameOf(picker.SquarePart!));
		Assert.AreEqual("Farbton", NameOf(picker.HueSliderPart!));
		Assert.AreEqual("Deckkraft", NameOf(picker.AlphaSliderPart!));
	}

	[TestMethod]
	public void TheSwatchGrid_IsAListWhoseItemsAreItsSwatches_NamedByTheirHexColorOrAsEmpty()
	{
		var red = ArgbColor.FromRgb(255, 0, 0);
		var blue = ArgbColor.FromRgb(0, 0, 255);

		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [red, null, blue]), SelectedColor = blue };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		Assert.AreEqual("List", ControlTypeOf(grid));
		Assert.AreEqual("Color swatches", NameOf(grid));

		AutomationPeer[] items = ChildrenOf(grid);

		Assert.HasCount(3, items);
		Assert.AreEqual(grid.Swatches[0].Name, items[0].GetName());
		Assert.AreEqual("Empty", items[1].GetName());
		Assert.AreEqual(grid.Swatches[2].Name, items[2].GetName());
		Assert.IsTrue(items.All(item => item.GetAutomationControlType().ToString() == "ListItem"));

		Assert.IsFalse(SelectionItemOf(items[0]).IsSelected);
		Assert.IsTrue(SelectionItemOf(items[2]).IsSelected);

		AutomationProperties.SetName(grid, "Recent");

		Assert.AreEqual("Recent", NameOf(grid));
	}

#if AVALONIA
	// A client reads the screen rectangle that the peer converts from the one it reports, and a peer that is no control converts only when it says how.
	[TestMethod]
	public void EachSwatchItem_ReportsTheScreenBoundsOfItsSwatch_SoAClientCanLocateIt()
	{
		var grid = new ColorSwatchGrid
		{
			Palette = new ColorPalette("Basic", [ArgbColor.FromRgb(255, 0, 0), null, ArgbColor.FromRgb(0, 0, 255)]),
			Columns = 3,
		};

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		AutomationPeer[] items = ChildrenOf(grid);

		foreach (AutomationPeer item in items)
		{
			global::Avalonia.Rect? screen = item.ToScreen(item.GetBoundingRectangle());

			Assert.IsNotNull(screen);
			Assert.IsGreaterThan(0.0, screen.Value.Width);
			Assert.IsGreaterThan(0.0, screen.Value.Height);
		}

		Assert.IsGreaterThan(
			items[0].ToScreen(items[0].GetBoundingRectangle())!.Value.Left,
			items[1].ToScreen(items[1].GetBoundingRectangle())!.Value.Left
		);
	}
#endif // AVALONIA

	[TestMethod]
	public void TheSwatchGridAndItsEmptySwatch_TakeTheirFallbackNamesFromTheLabels()
	{
		var grid = new ColorSwatchGrid
		{
			Palette = new ColorPalette("Basic", [null]),
			Labels = ColorPickerLabels.Default with { SwatchGridName = "Farbfelder", EmptySwatchName = "Leer" },
		};

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		Assert.AreEqual("Farbfelder", NameOf(grid));
		Assert.AreEqual("Leer", ChildrenOf(grid)[0].GetName());
		Assert.Throws<ArgumentException>(() => grid.Labels = null!);
	}

	[TestMethod]
	public void TheColorPickerButton_TakesItsFallbackNameFromTheLabelsOfItsPicker()
	{
		var button = new ColorPickerButton();

		button.Picker.Labels = ColorPickerLabels.Default with { ColorButtonName = "Farbe" };

		Assert.AreEqual("Farbe", NameOf(button));
	}

	[TestMethod]
	public void ADisabledSwatchGrid_RefusesToSelectOrInvokeASwatchItem()
	{
		var grid = new ColorSwatchGrid
		{
			Palette = new ColorPalette("Basic", [ArgbColor.FromRgb(255, 0, 0), ArgbColor.FromRgb(0, 255, 0)]),
			IsEnabled = false,
		};

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		List<ColorSwatchActionKind> gestures = [];

		grid.SwatchActionRequested += (_, e) => gestures.Add(e.Action);

		AutomationPeer item = ChildrenOf(grid)[1];

		Assert.Throws<DisabledException>(() => SelectionItemOf(item).Select());
		Assert.Throws<DisabledException>(() => SelectionItemOf(item).AddToSelection());
		Assert.Throws<DisabledException>(() => InvokeOf(item));
		Assert.IsEmpty(gestures);
	}
#if !AVALONIA

	[TestMethod]
	public void ASwatchItem_KeepsTheLocalizedControlTypeOfAListItem()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [ArgbColor.FromRgb(255, 0, 0)]) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		Assert.AreNotEqual(string.Empty, ChildrenOf(grid)[0].GetLocalizedControlType());
	}
#endif // AVALONIA

	[TestMethod]
	public void SelectingOrInvokingASwatchItem_RaisesTheGestureOfAClickOrADoubleClick()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [ArgbColor.FromRgb(255, 0, 0), ArgbColor.FromRgb(0, 255, 0)]) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		List<(int Index, ColorSwatchActionKind Action)> gestures = [];

		grid.SwatchActionRequested += (_, e) => gestures.Add((e.Index, e.Action));

		AutomationPeer[] items = ChildrenOf(grid);

		SelectionItemOf(items[1]).Select();
		InvokeOf(items[0]);

		Assert.AreSequenceEqual([(1, ColorSwatchActionKind.Choose), (0, ColorSwatchActionKind.Commit)], [.. gestures]);
		Assert.AreEqual(0, grid.CursorIndex);
	}

	[TestMethod]
	public void TheSwatchItems_FollowAChangeOfThePaletteAndOfTheSelectedColor()
	{
		var red = ArgbColor.FromRgb(255, 0, 0);
		var green = ArgbColor.FromRgb(0, 255, 0);

		var palette = new ColorPalette("Basic", [red, green], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette, SelectedColor = red };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		Assert.HasCount(2, ChildrenOf(grid));
		Assert.IsTrue(SelectionItemOf(ChildrenOf(grid)[0]).IsSelected);

		grid.SelectedColor = green;

		Assert.IsFalse(SelectionItemOf(ChildrenOf(grid)[0]).IsSelected);
		Assert.IsTrue(SelectionItemOf(ChildrenOf(grid)[1]).IsSelected);

		grid.Palette = new ColorPalette("Other", [red, green, ArgbColor.FromRgb(0, 0, 255)]);

		Assert.HasCount(3, ChildrenOf(grid));
	}

	[TestMethod]
	public void TheColorPickerButton_IsANamedButtonWhoseReadOnlyValueIsItsColor()
	{
		var button = new ColorPickerButton { Color = ArgbColor.FromRgb(255, 0, 0) };

		IValueProvider value = ValueOf(button);

		Assert.AreEqual("Button", ControlTypeOf(button));
		Assert.AreEqual("Color", NameOf(button));
		Assert.AreEqual(button.Color.ToHex(includeAlpha: true), value.Value);
		Assert.IsTrue(value.IsReadOnly);

		button.Color = ArgbColor.FromRgb(0, 0, 255);

		Assert.AreEqual(button.Color.ToHex(includeAlpha: true), value.Value);

		AutomationProperties.SetName(button, "Background");

		Assert.AreEqual("Background", NameOf(button));
	}

	[TestMethod]
	public void TheColorPickerButtonValue_HasTheFormatOfTheHexFieldOfItsPicker()
	{
		var button = new ColorPickerButton { Color = ArgbColor.FromRgb(255, 136, 0) };

		IValueProvider value = ValueOf(button);

		Assert.IsTrue(button.Picker.IsAlphaEnabled);
		Assert.AreEqual("#FFFF8800", value.Value);

		button.Picker.IsAlphaEnabled = false;

		Assert.AreEqual("#FF8800", value.Value);
	}

	[TestMethod]
	public void TheColorPickerButton_ExposesItsPopupAsExpandCollapse_AndExpandsAndCollapsesIt()
	{
		var button = new ColorPickerButton { Color = ArgbColor.FromRgb(255, 0, 0) };

		using IDisposable scope = TestHost.Realize(button);

		IExpandCollapseProvider pattern = ExpandCollapseOf(button);

		Assert.AreEqual(ExpandCollapseState.Collapsed, pattern.ExpandCollapseState);

		pattern.Expand();

		Assert.IsTrue(button.IsPickerOpen);
		Assert.AreEqual(ExpandCollapseState.Expanded, pattern.ExpandCollapseState);

		pattern.Collapse();
		ColorPickerTestHelpers.Pump(button);

		Assert.IsFalse(button.IsPickerOpen);
		Assert.AreEqual(ExpandCollapseState.Collapsed, pattern.ExpandCollapseState);
	}

#if !AVALONIA
	// A WPF items control exposes its items to automation, named by the object of the item unless the container is named, and Avalonia exposes the
	// container as raw with the template below it.
	[TestMethod]
	public void TheDefaultTemplateOfThePicker_NamesEachPaletteItemByThePaletteAndNotByItsTypeName()
	{
		var picker = new ColorPicker
		{
			Palettes = [new ColorPalette("Basic", [ArgbColor.FromRgb(255, 0, 0)]), new ColorPalette("Custom", [null], isEditable: true)],
		};

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(picker, 300.0, 800.0);

		AutomationPeer[] items = ChildrenOf(picker.PalettesPart!);

		Assert.HasCount(2, items);
		Assert.AreEqual("Basic", items[0].GetName());
		Assert.AreEqual("Custom", items[1].GetName());
	}
#endif // !AVALONIA

	[TestMethod]
	public void TheDefaultTemplateOfThePicker_NamesTheRecentGridFromTheLabels()
	{
		var picker = new ColorPicker { Labels = ColorPickerLabels.Default with { RecentColors = "Zuletzt" } };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual("Zuletzt", NameOf(picker.RecentPart!));
	}

#if AVALONIA
	private static AutomationPeer PeerOf(Element element) => ControlAutomationPeer.CreatePeerForElement(element);

	private static IRangeValueProvider RangeOf(Element element) => (IRangeValueProvider)PeerOf(element);

	private static IValueProvider ValueOf(Element element) => (IValueProvider)PeerOf(element);

	private static IExpandCollapseProvider ExpandCollapseOf(Element element) => (IExpandCollapseProvider)PeerOf(element);

	private static bool HasRangeValue(Element element) => PeerOf(element) is IRangeValueProvider;

	private static AutomationPeer[] ChildrenOf(Element element) => [.. PeerOf(element).GetChildren()];

	private static ISelectionItemProvider SelectionItemOf(AutomationPeer peer) => (ISelectionItemProvider)peer;

	private static void InvokeOf(AutomationPeer peer) => ((IInvokeProvider)peer).Invoke();
#else
	private static AutomationPeer PeerOf(Element element) => UIElementAutomationPeer.CreatePeerForElement(element);

	private static IRangeValueProvider RangeOf(Element element) => (IRangeValueProvider)PeerOf(element).GetPattern(PatternInterface.RangeValue);

	private static IValueProvider ValueOf(Element element) => (IValueProvider)PeerOf(element).GetPattern(PatternInterface.Value);

	private static IExpandCollapseProvider ExpandCollapseOf(Element element) =>
		(IExpandCollapseProvider)PeerOf(element).GetPattern(PatternInterface.ExpandCollapse);

	private static bool HasRangeValue(Element element) => PeerOf(element).GetPattern(PatternInterface.RangeValue) is not null;

	private static AutomationPeer[] ChildrenOf(Element element) => [.. PeerOf(element).GetChildren()];

	private static ISelectionItemProvider SelectionItemOf(AutomationPeer peer) =>
		(ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem);

	private static void InvokeOf(AutomationPeer peer) => ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
#endif // AVALONIA

	private static string ControlTypeOf(Element element) => PeerOf(element).GetAutomationControlType().ToString();

	private static string ClassNameOf(Element element) => PeerOf(element).GetClassName();

	private static string NameOf(Element element) => PeerOf(element).GetName();
}
