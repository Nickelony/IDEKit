using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the strip of the pinned headers as a lookless control: its template, its keys, its host part and a switch
/// of the theme variant.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class StickyScrollStripTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void SwitchToDark(Control element)
	{
#if AVALONIA
		TopLevel.GetTopLevel(element)!.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		Window window = Window.GetWindow(element)!;

		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
	}

	private static ContentPresenter FindPart(Control control, string name) =>
#if AVALONIA
		control.GetVisualDescendants().OfType<ContentPresenter>().Single(part => part.Name == name);
#else
		(ContentPresenter)control.Template.FindName(name, control);
#endif

	private static StickyScrollStrip CreateStripWithOneHeader()
	{
		var strip = new StickyScrollStrip { RowHeight = 18.0 };
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		strip.SetHeaders([new(symbol, 0, "function f()")]);

		return strip;
	}

	[TestMethod]
	public void Realize_GivesTheStripTheLightValuesOfItsKeys()
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();

		using (TestHost.Realize(strip))
		{
			Assert.AreEqual(1, strip.TemplateApplyCount);
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(strip.Background));
			Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(strip.Foreground));
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnTheStrip_TakesTheOverrideWithoutATemplate()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		StickyScrollStrip strip = CreateStripWithOneHeader();

		strip.Resources[LanguageFeaturesResourceKeys.StickyScrollStripBackground] = background;

		using (TestHost.Realize(strip))
			Assert.AreSame(background, strip.Background);
	}

	[TestMethod]
	public void Realize_ShowsThePanelOfTheRowsInTheHostPart()
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();

		using (TestHost.Realize(strip))
			Assert.AreSame(strip.Rows, FindPart(strip, StickyScrollStrip.RowsHostPartName).Content);
	}

#if AVALONIA
	[TestMethod]
	public void Row_PressAndReleaseOfTheLeftButton_RaisesHeaderActivated()
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();
		int clicks = 0;

		strip.HeaderActivated += (_, _) => clicks++;

		Border row = RowsOf(strip).Single();

		Assert.IsTrue(RaisePress(row, PointerUpdateKind.LeftButtonPressed).Handled);
		Assert.IsTrue(RaiseRelease(row, MouseButton.Left).Handled);
		Assert.AreEqual(1, clicks);
	}

	[TestMethod]
	[DataRow(PointerUpdateKind.RightButtonPressed, MouseButton.Right)]
	[DataRow(PointerUpdateKind.MiddleButtonPressed, MouseButton.Middle)]
	public void Row_PressAndReleaseOfAnotherButton_RaisesNoClickAndLeavesTheEventsToTheEditor(PointerUpdateKind kind, MouseButton button)
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();
		int clicks = 0;

		strip.HeaderActivated += (_, _) => clicks++;

		Border row = RowsOf(strip).Single();

		Assert.IsFalse(RaisePress(row, kind).Handled);
		Assert.IsFalse(RaiseRelease(row, button).Handled);
		Assert.AreEqual(0, clicks);
	}

	private static IReadOnlyList<Border> RowsOf(StickyScrollStrip strip) => [.. strip.Rows.Children.OfType<Border>()];

	private static PointerPressedEventArgs RaisePress(Border row, PointerUpdateKind kind)
	{
		var press = new PointerPressedEventArgs(
			source: row,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: row,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: new PointerPointProperties(RawInputModifiers.None, kind),
			modifiers: KeyModifiers.None
		);

		row.RaiseEvent(press);

		return press;
	}

	private static PointerReleasedEventArgs RaiseRelease(Border row, MouseButton button)
	{
		var release = new PointerReleasedEventArgs(
			source: row,
			pointer: new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
			rootVisual: row,
			rootVisualPosition: default,
			timestamp: 0UL,
			properties: default,
			modifiers: KeyModifiers.None,
			initialPressMouseButton: button
		);

		row.RaiseEvent(release);

		return release;
	}
#endif // AVALONIA
	[TestMethod]
	public void SetHeaders_AgainAndAgain_NeverAppliesTheTemplateAgain()
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();

		using (TestHost.Realize(strip))
		{
			var symbol = new DocumentSymbol("g", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

			strip.SetHeaders([new(symbol, 0, "second"), new(symbol, 1, "third")]);
			strip.SetHeaders([new(symbol, 0, "fourth")]);

			Assert.AreEqual(1, strip.TemplateApplyCount);
		}
	}
}
