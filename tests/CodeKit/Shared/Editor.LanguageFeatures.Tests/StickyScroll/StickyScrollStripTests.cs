using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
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

#endif // AVALONIAEDIT

/// <summary>Covers the strip of the pinned headers as a lookless control: its template, its keys, its host part and a switch of the theme variant.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class StickyScrollStripTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void SwitchToDark(Control element)
	{
#if AVALONIAEDIT
		TopLevel.GetTopLevel(element)!.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		Window window = Window.GetWindow(element)!;

		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
	}

	private static ContentPresenter FindPart(Control control, string name) =>
#if AVALONIAEDIT
		control.GetVisualDescendants().OfType<ContentPresenter>().Single(part => part.Name == name);
#else
		(ContentPresenter)control.Template.FindName(name, control);
#endif

	private static StickyScrollStrip CreateStripWithOneHeader()
	{
		var strip = new StickyScrollStrip { RowHeight = 18.0 };
		var symbol = new DocumentSymbol("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		strip.ShowHeaders([new(symbol, 0, "function f()")]);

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

	[TestMethod]
	public void ShowHeaders_AgainAndAgain_NeverAppliesTheTemplateAgain()
	{
		StickyScrollStrip strip = CreateStripWithOneHeader();

		using (TestHost.Realize(strip))
		{
			var symbol = new DocumentSymbol("g", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

			strip.ShowHeaders([new(symbol, 0, "second"), new(symbol, 1, "third")]);
			strip.ShowHeaders([new(symbol, 0, "fourth")]);

			Assert.AreEqual(1, strip.TemplateApplyCount);
		}
	}
}
