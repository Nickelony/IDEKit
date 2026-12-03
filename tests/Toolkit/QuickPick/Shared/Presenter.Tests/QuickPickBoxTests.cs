#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless box of a quick pick: the default template finds every part, the theme gives the Light,
/// Dark and high-contrast values, a key set by the host wins without touching the template, the states show
/// and hide their parts, and the template draws a row of each kind.
/// </summary>
[STATestClass]
public sealed class QuickPickBoxTests
{
	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate_WithoutAWindowInWpf()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsNotNull(box.Input);
		Assert.IsNotNull(box.PlaceholderPart);
		Assert.IsNotNull(box.BusyBar);
		Assert.IsNotNull(box.List);

#if !AVALONIA
		Assert.IsNull(PresentationSource.FromVisual(box), "A WPF box is realized with no window.");
#endif // !AVALONIA
	}

	[TestMethod]
	public void ABox_AppliesItsTemplateOnce_AndAPropertyChangeUpdatesTheSameParts()
	{
		var box = new QuickPickBox();
		int applications = 0;

#if AVALONIA
		box.TemplateApplied += (_, _) => applications++;
#endif // AVALONIA

		using IDisposable scope = TestHost.Realize(box);

		var parts = new object?[] { box.Input, box.PlaceholderPart, box.BusyBar, box.List };

		box.Placeholder = "Go to line";
		box.MaxVisibleRows = 4;
		box.MinRowHeight = 30.0;
		box.IsBusy = true;
		box.Rows = [Model(QuickPickRow.ForMessage("Nothing"))];

		Assert.AreSequenceEqual(parts, [box.Input, box.PlaceholderPart, box.BusyBar, box.List]);

#if AVALONIA
		Assert.AreEqual(1, applications, "A rebind sets properties and never applies the template again.");
#else
		Assert.IsFalse(box.ApplyTemplate(), "The template of a control that is realized is not applied again.");
		Assert.AreEqual(0, applications);
#endif // AVALONIA
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(box.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(box.Foreground));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(box.BorderBrush));
		Assert.AreEqual(Color.FromRgb(0x00, 0x78, 0xD4), ColorOf((Brush?)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected)));
		Assert.AreEqual(Color.FromRgb(0xE8, 0xE8, 0xE8), ColorOf((Brush?)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundHover)));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf((Brush?)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowForegroundSelected)));
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		AssertDarkValue(QuickPickResourceKeys.QuickPickBoxBackground, Color.FromRgb(0x25, 0x25, 0x26));
		AssertDarkValue(QuickPickResourceKeys.QuickPickBoxForeground, Color.FromRgb(0xD4, 0xD4, 0xD4));
		AssertDarkValue(QuickPickResourceKeys.QuickPickBoxBorderBrush, Color.FromRgb(0x55, 0x55, 0x55));
		AssertDarkValue(QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected, Color.FromRgb(0x09, 0x4F, 0x8B));
		AssertDarkValue(QuickPickResourceKeys.QuickPickBoxRowBackgroundHover, Color.FromRgb(0x2A, 0x2D, 0x2E));
	}

	[TestMethod]
	public void TheInput_StartsWithTheColorsOfTheBox_InTheLightTheme()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(ColorOf(box.Background), ColorOf(box.Input!.Background));
		Assert.AreEqual(ColorOf(box.BorderBrush), ColorOf(box.Input.BorderBrush));
		Assert.AreEqual(ColorOf(box.Foreground), ColorOf(box.Input.Foreground));
		Assert.AreEqual(ColorOf(box.Foreground), ColorOf(box.PlaceholderPart!.Foreground));
	}

	[TestMethod]
	public void TheInput_TakesItsColorsFromItsOwnKeys_SoAHostColorsItApartFromTheBox()
	{
		var box = new QuickPickBox();

		box.Resources[QuickPickResourceKeys.QuickPickBoxInputBackground] = new SolidColorBrush(Colors.Magenta);
		box.Resources[QuickPickResourceKeys.QuickPickBoxInputBorderBrush] = new SolidColorBrush(Colors.Green);
		box.Resources[QuickPickResourceKeys.QuickPickBoxInputForeground] = new SolidColorBrush(Colors.Orange);

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Colors.Magenta, ColorOf(box.Input!.Background));
		Assert.AreEqual(Colors.Green, ColorOf(box.Input.BorderBrush));
		Assert.AreEqual(Colors.Orange, ColorOf(box.Input.Foreground));
		Assert.AreEqual(Colors.Orange, ColorOf(box.PlaceholderPart!.Foreground));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(box.Background), "The box keeps its own background.");
	}

	[TestMethod]
	public void TheInput_FollowsTheKeysOfTheBox_WhenAHostSetsNoKeyOfTheInput()
	{
		var box = new QuickPickBox();

		box.Resources[QuickPickResourceKeys.QuickPickBoxBackground] = new SolidColorBrush(Colors.Magenta);
		box.Resources[QuickPickResourceKeys.QuickPickBoxBorderBrush] = new SolidColorBrush(Colors.Green);
		box.Resources[QuickPickResourceKeys.QuickPickBoxForeground] = new SolidColorBrush(Colors.Orange);

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsNull(box.InputBackground);
		Assert.IsNull(box.InputBorderBrush);
		Assert.IsNull(box.InputForeground);
		Assert.AreEqual(Colors.Magenta, ColorOf(box.Input!.Background));
		Assert.AreEqual(Colors.Green, ColorOf(box.Input.BorderBrush));
		Assert.AreEqual(Colors.Orange, ColorOf(box.Input.Foreground));
		Assert.AreEqual(Colors.Orange, ColorOf(box.PlaceholderPart!.Foreground));
	}

	[TestMethod]
	public void TheInput_TakesAPropertyOfTheHost_AndFallsBackToTheBoxWhenTheHostClearsIt()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		box.InputBackground = new SolidColorBrush(Colors.Magenta);
		box.InputForeground = new SolidColorBrush(Colors.Orange);

		Assert.AreEqual(Colors.Magenta, ColorOf(box.Input!.Background));
		Assert.AreEqual(Colors.Orange, ColorOf(box.Input.Foreground));
		Assert.AreEqual(Colors.Orange, ColorOf(box.PlaceholderPart!.Foreground));

		box.Background = new SolidColorBrush(Colors.Green);

		Assert.AreEqual(Colors.Magenta, ColorOf(box.Input.Background), "A color of the input wins over the box.");

		box.InputBackground = null;
		box.InputForeground = null;

		Assert.AreEqual(Colors.Green, ColorOf(box.Input.Background));
		Assert.AreEqual(ColorOf(box.Foreground), ColorOf(box.Input.Foreground));
		Assert.AreEqual(ColorOf(box.Foreground), ColorOf(box.PlaceholderPart.Foreground));
	}

	[TestMethod]
	public void TheInputPaddingAndThePlaceholderMargin_StartAtTheDefaultLayout_AndFollowTheProperties()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(new Thickness(6.0, 4.0, 6.0, 4.0), box.InputPadding);
		Assert.AreEqual(new Thickness(9.0, 0.0, 0.0, 0.0), box.PlaceholderMargin);
		Assert.AreEqual(box.InputPadding, box.Input!.Padding);
		Assert.AreEqual(box.PlaceholderMargin, box.PlaceholderPart!.Margin);

		box.InputPadding = new Thickness(10.0, 2.0, 10.0, 2.0);
		box.PlaceholderMargin = new Thickness(13.0, 0.0, 0.0, 0.0);

		Assert.AreEqual(new Thickness(10.0, 2.0, 10.0, 2.0), box.Input.Padding);
		Assert.AreEqual(new Thickness(13.0, 0.0, 0.0, 0.0), box.PlaceholderPart.Margin);
	}

	[TestMethod]
	public void TheFrame_HasNoCornerRadiusByDefault_AndAHostRestoresTheRoundedLookWithTheProperty()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(new CornerRadius(0.0), box.CornerRadius);

		box.CornerRadius = new CornerRadius(6.0);

		Assert.AreEqual(new CornerRadius(6.0), box.CornerRadius);
	}

#if !AVALONIA
	[TestMethod]
	public void TheShadow_IsASetterOfTheStyle_SoALocalValueClearsIt()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsInstanceOfType<DropShadowEffect>(box.Effect);

		box.Effect = null;

		Assert.IsNull(box.Effect);
	}
#endif // !AVALONIA

	[TestMethod]
	public void TheHighContrastTheme_FollowsTheSystemColorsInWpfAndHasAFixedPaletteInAvalonia()
	{
#if AVALONIA
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Colors.Black, HighContrastColorOf(box, QuickPickResourceKeys.QuickPickBoxBackground));
		Assert.AreEqual(Colors.White, HighContrastColorOf(box, QuickPickResourceKeys.QuickPickBoxForeground));
		Assert.AreEqual(Colors.White, HighContrastColorOf(box, QuickPickResourceKeys.QuickPickBoxBorderBrush));
		Assert.AreEqual(Color.FromRgb(0x1A, 0xEB, 0xFF), HighContrastColorOf(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected));
		Assert.AreEqual(Colors.Black, HighContrastColorOf(box, QuickPickResourceKeys.QuickPickBoxRowForegroundSelected));
#else
		var classic = new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Nickelony.Toolkit.QuickPick.Wpf;component/Themes/Classic.xaml"),
		};

		Assert.AreEqual(SystemColors.WindowColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxBackground]));
		Assert.AreEqual(SystemColors.WindowTextColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxForeground]));
		Assert.AreEqual(SystemColors.WindowFrameColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxBorderBrush]));
		Assert.AreEqual(SystemColors.HighlightColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected]));
		Assert.AreEqual(SystemColors.HighlightTextColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxRowForegroundSelected]));
		Assert.AreEqual(SystemColors.HighlightColor, ColorOf((Brush?)classic[QuickPickResourceKeys.QuickPickBoxBusyBarForeground]));
#endif // AVALONIA
	}

	[TestMethod]
	public void TheOpacities_AreDoubleKeys_AndTheRowsReadThem()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(0.65, (double)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowOpacityDimmed)!);
		Assert.AreEqual(0.45, (double)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowOpacityDisabled)!);
		Assert.AreEqual(0.55, (double)Lookup(box, QuickPickResourceKeys.QuickPickBoxPlaceholderOpacity)!);
		Assert.AreEqual(0.55, box.PlaceholderPart!.Opacity);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		var box = new QuickPickBox();

		box.Resources[QuickPickResourceKeys.QuickPickBoxBackground] = new SolidColorBrush(Colors.Magenta);
		box.Resources[QuickPickResourceKeys.QuickPickBoxPlaceholderOpacity] = 0.2;

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Colors.Magenta, ColorOf(box.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(box.Foreground), "Only the overridden key changes.");
		Assert.AreEqual(0.2, box.PlaceholderPart!.Opacity);
	}

	[TestMethod]
	public void APropertyOfTheHost_WinsOverTheTheme()
	{
		var box = new QuickPickBox { Background = new SolidColorBrush(Colors.Orange), Width = 321.0 };

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Colors.Orange, ColorOf(box.Background));
		Assert.AreEqual(321.0, box.Width);
	}

	[TestMethod]
	public void TheDefaults_AreTenRowsOf24UnitsAtTwelveFromTheTopOfAWindowOf600Units()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(10, box.MaxVisibleRows);
		Assert.AreEqual(24.0, box.MinRowHeight);
		Assert.AreEqual(12.0, box.TopOffset);
		Assert.AreEqual(600.0, box.Width);
		Assert.AreEqual(240.0, box.List!.MaxHeight);
	}

	[TestMethod]
	public void MaxVisibleRowsAndMinRowHeight_BoundTheHeightOfTheList()
	{
		var box = new QuickPickBox { MaxVisibleRows = 3, MinRowHeight = 20.0 };

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(60.0, box.List!.MaxHeight);

		box.MaxVisibleRows = 5;

		Assert.AreEqual(100.0, box.List.MaxHeight);
	}

	[TestMethod]
	public void AMeasureThatIsOutOfRange_Throws()
	{
		var box = new QuickPickBox();

		Assert.Throws<ArgumentException>(() => box.MaxVisibleRows = 0);
		Assert.Throws<ArgumentException>(() => box.MinRowHeight = 0.0);
		Assert.Throws<ArgumentException>(() => box.MinRowHeight = double.NaN);
		Assert.Throws<ArgumentException>(() => box.TopOffset = -1.0);
		Assert.Throws<ArgumentException>(() => box.TopOffset = double.PositiveInfinity);
		Assert.Throws<ArgumentException>(() => box.Placeholder = null!);
	}

	[TestMethod]
	public void TheBusyBar_ShowsOnlyWhileTheBoxIsBusy()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsFalse(TestQuickPickInput.IsShown(box.BusyBar!));

		box.IsBusy = true;

		Assert.IsTrue(TestQuickPickInput.IsShown(box.BusyBar!));

		box.IsBusy = false;

		Assert.IsFalse(TestQuickPickInput.IsShown(box.BusyBar!));
	}

	[TestMethod]
	public void TheList_ShowsOnlyWhileTheBoxHasRows()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsFalse(box.HasRows);
		Assert.IsFalse(TestQuickPickInput.IsShown(box.List!));

		box.Rows = [Model(QuickPickRow.ForMessage("Nothing"))];

		Assert.IsTrue(box.HasRows);
		Assert.IsTrue(TestQuickPickInput.IsShown(box.List!));

		box.Rows = [];

		Assert.IsFalse(box.HasRows);
		Assert.IsFalse(TestQuickPickInput.IsShown(box.List!));
	}

	[TestMethod]
	public void ThePlaceholder_ShowsOnlyWhileTheInputIsEmpty_AndNamesTheInput()
	{
		var box = new QuickPickBox { Placeholder = "Go to line" };

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual("Go to line", box.PlaceholderPart!.Text);
		Assert.AreEqual("Go to line", TestQuickPickInput.AutomationNameOf(box.Input!));
		Assert.IsFalse(box.HasText);
		Assert.IsTrue(TestQuickPickInput.IsShown(box.PlaceholderPart));

		box.Input!.Text = "12";

		Assert.IsTrue(box.HasText);
		Assert.IsFalse(TestQuickPickInput.IsShown(box.PlaceholderPart));

		box.Input.Text = string.Empty;

		Assert.IsTrue(TestQuickPickInput.IsShown(box.PlaceholderPart));
	}

	[TestMethod]
	public void SetActiveRow_SelectsTheRow_AndAnIndexBelowZeroClearsTheSelection()
	{
		var box = new QuickPickBox
		{
			Rows = [Model(QuickPickRow.ForItem(new QuickPickItem("a", "alpha"))), Model(QuickPickRow.ForItem(new QuickPickItem("b", "beta")))],
		};

		using IDisposable scope = TestHost.Realize(box);

		box.SetActiveRow(1);

		Assert.AreEqual(1, box.List!.SelectedIndex);

		box.SetActiveRow(-1);

		Assert.AreEqual(-1, box.List.SelectedIndex);
	}

	[TestMethod]
	public void TheRows_AreAsWideAsTheInput_WithNoPaddingBetweenTheListAndTheBox()
	{
		var box = new QuickPickBox { Rows = [Model(QuickPickRow.ForItem(new QuickPickItem("save", "Save File")))] };

		using IDisposable scope = TestHost.Realize(box);

		TestQuickPickInput.LayOut(box);

		var row = (Element)TestQuickPickInput.ContainerOf(box.List!, 0);

#if AVALONIA
		double rowWidth = row.Bounds.Width;
		double inputWidth = box.Input!.Bounds.Width;
#else
		double rowWidth = row.ActualWidth;
		double inputWidth = box.Input!.ActualWidth;
#endif // AVALONIA

		Assert.IsGreaterThan(0.0, inputWidth);
		Assert.AreEqual(inputWidth, rowWidth, 0.01, "The list neither pads nor frames the rows.");
	}

	[TestMethod]
	public void TheHoverKey_IsABrushThatDiffersFromTheSelectedKey_InTheLightTheme()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Brush hover = (Brush)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundHover)!;
		Brush selected = (Brush)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundSelected)!;

		Assert.AreNotEqual(ColorOf(selected), ColorOf(hover));
	}

	[TestMethod]
	public void AKeyOfTheHost_MapsTheHoverBrush()
	{
		var box = new QuickPickBox();

		box.Resources[QuickPickResourceKeys.QuickPickBoxRowBackgroundHover] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(box);

		Assert.AreEqual(Colors.Magenta, ColorOf((Brush?)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowBackgroundHover)));
	}

	[TestMethod]
	public void TheList_OfTheDefaultTemplate_IsTheRowListOfThePackage()
	{
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsInstanceOfType<QuickPickRowList>(box.List);
	}

#if !AVALONIA
	[TestMethod]
	public void TheRowList_HasAStyleOfItsOwn_SoTheImplicitListBoxStyleOfAHostDoesNotReachIt()
	{
		var box = new QuickPickBox();
		var hostStyle = new Style(typeof(ListBox));

		hostStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(20)));
		hostStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(5)));
		box.Resources[typeof(ListBox)] = hostStyle;

		using IDisposable scope = TestHost.Realize(box);

		Assert.IsInstanceOfType<QuickPickRowList>(box.List);
		Assert.AreEqual(new Thickness(0), box.List!.Padding);
		Assert.AreEqual(new Thickness(0), box.List.BorderThickness);
	}
#endif // !AVALONIA

	[TestMethod]
	public void Rows_OfEveryKind_AreDrawnByTheTemplateOfTheirKind()
	{
		var item = new QuickPickItem("save", "Save File")
		{
			Description = "File",
			Detail = "Writes the document",
			TrailingText = "Ctrl+S",
			LabelHighlights = [new(0, 4)],
		};

		var box = new QuickPickBox
		{
			Rows =
			[
				Model(QuickPickRow.ForSeparator("Files")),
				Model(QuickPickRow.ForItem(item)),
				Model(QuickPickRow.ForMessage("No matching results")),
			],
		};

		using IDisposable scope = TestHost.Realize(box);

		TestQuickPickInput.LayOut(box);

		var separator = TestQuickPickInput.ContainerOf(box.List!, 0);
		var itemRow = TestQuickPickInput.ContainerOf(box.List!, 1);
		var message = TestQuickPickInput.ContainerOf(box.List!, 2);

		Assert.AreSequenceEqual(["Files"], TestQuickPickInput.TextsOf(separator));
		Assert.AreSequenceEqual(["No matching results"], TestQuickPickInput.TextsOf(message));
		Assert.AreSequenceEqual(["Ctrl+S", "Save File", "File", "Writes the document"], TestQuickPickInput.TextsOf(itemRow));
		Assert.AreSequenceEqual(["Save"], TestQuickPickInput.BoldTextsOf(itemRow));
	}

	[TestMethod]
	public void TheText_OfEveryKindOfRow_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		var item = new QuickPickItem("save", "Save File")
		{
			Description = "File",
			Detail = "Writes the document",
			TrailingText = "Ctrl+S",
			LabelHighlights = [new(0, 4)],
		};

		var box = new QuickPickBox
		{
			Rows =
			[
				Model(QuickPickRow.ForSeparator("Files")),
				Model(QuickPickRow.ForItem(item)),
				Model(QuickPickRow.ForMessage("No matching results")),
			],
		};

		using IDisposable host = TextBlockStyleTestHelpers.Install();

		using IDisposable scope = TestHost.Realize(box);

		TestQuickPickInput.LayOut(box);
		box.SetActiveRow(1);
		TestQuickPickInput.LayOut(box);

		Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(box), "The text takes the foreground of the box, and of the selected row, from the control.");

		var selectedColor = ColorOf((Brush?)Lookup(box, QuickPickResourceKeys.QuickPickBoxRowForegroundSelected));

		foreach (var block in TestHost.FindVisualDescendants<TextBlock>(TestQuickPickInput.ContainerOf(box.List!, 1)))
			Assert.AreEqual(selectedColor, ColorOf(block.Foreground), "The text of the selected row takes the selected foreground.");
	}

	[TestMethod]
	public void ABoxThatAHostFillsItself_ShowsTheRowsOfItsOwnModelsWithoutAPresenter()
	{
		var item = new QuickPickItem("save", "Save File") { TrailingText = "Ctrl+S" };
		var model = new QuickPickRowModel(QuickPickRow.ForItem(item));
		var box = new QuickPickBox { Rows = [model] };

		using IDisposable scope = TestHost.Realize(box);

		TestQuickPickInput.LayOut(box);

		Assert.IsTrue(box.HasRows);
		Assert.AreSame(model, Assert.ContainsSingle(box.Rows!));
		Assert.Contains("Save File", TestQuickPickInput.TextsOf(TestQuickPickInput.ContainerOf(box.List!, 0)));
	}

#if !AVALONIA
	// An Avalonia list exposes its rows as raw containers and not as items, so the heading has no selection to hide there.
	[TestMethod]
	public void AGroupHeadingAndAMessage_AreNoSelectableItemsToAutomation_WhileAnItemIs()
	{
		var item = new QuickPickItem("save", "Save File");

		var box = new QuickPickBox
		{
			Rows =
			[
				Model(QuickPickRow.ForSeparator("Files")),
				Model(QuickPickRow.ForItem(item)),
				Model(QuickPickRow.ForMessage("No matching results")),
			],
		};

		using IDisposable scope = TestHost.Realize(box);

		TestQuickPickInput.LayOut(box);

		AutomationPeer[] rows = [.. UIElementAutomationPeer.CreatePeerForElement(box.List!).GetChildren()];

		Assert.HasCount(3, rows);
		Assert.IsNull(rows[0].GetPattern(PatternInterface.SelectionItem));
		Assert.IsNotNull(rows[1].GetPattern(PatternInterface.SelectionItem));
		Assert.IsNull(rows[2].GetPattern(PatternInterface.SelectionItem));
		Assert.AreEqual("Files", rows[0].GetName());
		Assert.AreEqual(AutomationControlType.Text, rows[0].GetAutomationControlType());
	}
#endif // !AVALONIA

	private static QuickPickRowModel Model(QuickPickRow row) => new(row, resolveIcon: null);

	private static void AssertDarkValue(object key, Color expected)
	{
#if AVALONIA
		var box = new QuickPickBox();

		using IDisposable scope = TestHost.Realize(box);

		box.TryFindResource(key, ThemeVariant.Dark, out object? value);

		Assert.AreEqual(expected, ColorOf((IBrush?)value));
#else
		var dark = new ResourceDictionary { Source = QuickPickResourceKeys.DarkThemeUri };

		Assert.AreEqual(expected, ColorOf((Brush?)dark[key]));
#endif // AVALONIA
	}

#if AVALONIA
	private static Color HighContrastColorOf(QuickPickBox box, object key)
	{
		box.TryFindResource(key, ThemeVariantResolver.HighContrast, out object? value);
		return ColorOf((IBrush?)value);
	}
#endif // AVALONIA

	private static object? Lookup(QuickPickBox box, object key)
	{
#if AVALONIA
		box.TryFindResource(key, box.ActualThemeVariant, out object? value);
		return value;
#else
		return box.TryFindResource(key);
#endif // AVALONIA
	}

	private static Color ColorOf(Brush? brush)
	{
#if AVALONIA
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIA
	}
}
