using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using CompletionPopup = AvaloniaEdit.CodeCompletion.CompletionWindow;
using Brush = Avalonia.Media.IBrush;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionWindowTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the look of the completion window frame: the Light values of its keys, a host override of a key and a switch of the theme variant.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionWindowThemeTests
{
	private static Color ColorOf(object? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void OpenOrRefresh_GivesTheFrameTheLightValuesOfItsKeys()
	{
		using (OpenedWindow opened = Open())
		{
			var frame = GetFrameElement(opened.Window);

			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(frame.Background));
			Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(GetForeground(opened.Window)));
			Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(frame.BorderBrush));
			Assert.AreEqual(1.0, frame.BorderThickness.Left);
		}
	}

	[TestMethod]
	public void OpenOrRefresh_WithAKeyOverriddenOnTheHostWindow_TakesTheOverride()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		using (OpenedWindow opened = Open(configureHost: window => window.Resources[LanguageFeaturesResourceKeys.CompletionPresenterWindowBackground] = background))
			Assert.AreSame(background, GetFrameElement(opened.Window).Background);
	}

	[TestMethod]
	public void OpenOrRefresh_ThenASwitchToDark_RestylesTheOpenWindowWithoutAnotherOpen()
	{
		using (OpenedWindow opened = Open())
		{
			var frame = GetFrameElement(opened.Window);

			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(frame.Background));

#if AVALONIAEDIT
			opened.Host.RequestedThemeVariant = ThemeVariant.Dark;
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			opened.Host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
			TestHost.PumpDispatcher(opened.Host.Dispatcher, DispatcherPriority.Background);
#endif

			Assert.IsTrue(IsShown(opened.Window));
			Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(frame.Background));
			Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(GetForeground(opened.Window)));
			Assert.AreEqual(Color.FromRgb(0x55, 0x55, 0x55), ColorOf(frame.BorderBrush));
		}
	}

	private static OpenedWindow Open(Action<HostWindow>? configureHost = null)
	{
		(CompletionController Controller, CompletionWindowPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		configureHost?.Invoke(hosted.HostWindow);

		Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

		CompletionPopup window = hosted.Presenter.ActiveWindow ?? throw new InvalidOperationException("The completion window was not tracked.");

		return new OpenedWindow(Controller: hosted.Controller, Completion: hosted.Completion, Host: hosted.HostWindow, window);
	}

	// Ends the session in the order the presenters ask for: the controller, the completion presenter, then the host window.
	private sealed record OpenedWindow(CompletionController Controller, CompletionPresenter Completion, HostWindow Host, CompletionPopup Window) : IDisposable
	{
		public void Dispose()
		{
			Controller.Dispose();
			Completion.Dispose();
			Host.Dispose();
		}
	}
}
