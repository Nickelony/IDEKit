using Nickelony.CodeKit.LanguageFeatures.Hover;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the frame of the hover and signature-help popups as a lookless control: its template, its keys and a switch of the theme variant.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FeaturePopupChromeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void Realize_GivesTheFrameTheLightValuesOfItsKeys()
	{
		var chrome = new FeaturePopupChrome { Content = new TextBlock { Text = "content" } };

		using (TestHost.Realize(chrome))
		{
			Assert.AreEqual(1, chrome.TemplateApplyCount);
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(chrome.Background));
			Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(chrome.Foreground));
			Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(chrome.BorderBrush));
			Assert.AreEqual(600.0, chrome.MaxWidth);
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnTheFrame_TakesTheOverrideWithoutATemplate()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var chrome = new FeaturePopupChrome();

		chrome.Resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground] = background;

		using (TestHost.Realize(chrome))
			Assert.AreSame(background, chrome.Background);
	}

	[TestMethod]
	public void Content_AssignedAgain_NeverAppliesTheTemplateAgain()
	{
		var chrome = new FeaturePopupChrome { Content = new TextBlock { Text = "first" } };

		using (TestHost.Realize(chrome))
		{
			chrome.Content = new TextBlock { Text = "second" };
			chrome.Content = null;
			chrome.Content = new TextBlock { Text = "third" };

			Assert.AreEqual(1, chrome.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Show_ThenASwitchToDark_RestylesTheOpenFrameWithoutAnotherShow()
	{
		using var host = new PopupTestHost("first line");
		HostWindow hostWindow = host.Window;

		using var presenter = new HoverPresenter(host.Editor.TextArea, static (_, _) => new TextBlock { Text = "content" });

		presenter.Show(new HoverInformation("hover"), null, 0);

		FeaturePopupChrome chrome = presenter.Popup.Chrome;

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(chrome.Background));

#if AVALONIAEDIT
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.IsTrue(presenter.IsOpen);
		Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(chrome.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(chrome.Foreground));
	}

#if AVALONIAEDIT
	[TestMethod]
	public void Show_GivesTheFrameOfAnOpenPopupItsTemplateThroughTheLogicalParentOfThePopup()
	{
		using var host = new PopupTestHost("first line");

		using var presenter = new HoverPresenter(host.Editor.TextArea, static (_, _) => new TextBlock { Text = "content" });

		presenter.Show(new HoverInformation("hover"), null, 0);

		Assert.IsNotNull(presenter.Popup.Chrome.Template, "The frame of a popup outside the logical tree would draw no look.");
	}
#endif // AVALONIAEDIT
}
