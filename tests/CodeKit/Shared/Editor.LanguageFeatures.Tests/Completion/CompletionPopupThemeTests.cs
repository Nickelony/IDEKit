using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Brush = Avalonia.Media.IBrush;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionPresenterTestHelpers;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the look of the completion popup frame: the Light values of its keys, a host override of a key and a switch
/// of the theme variant.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionPopupThemeTests
{
	private static Color ColorOf(object? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void OpenOrRefresh_GivesTheFrameTheLightValuesOfItsKeys()
	{
		using OpenedPopup opened = Open();
		var frame = GetFrameElement(opened.Popup);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(frame.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(GetForeground(opened.Popup)));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(frame.BorderBrush));
		Assert.AreEqual(1.0, frame.BorderThickness.Left);
	}

	[TestMethod]
	public void OpenOrRefresh_WithAKeyOverriddenOnTheHostWindow_TakesTheOverride()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		using OpenedPopup opened = Open(configureHost: host =>
			host.Resources[LanguageFeaturesResourceKeys.CompletionPresenterPopupBackground] = background
		);

		Assert.AreSame(background, GetFrameElement(opened.Popup).Background);
	}

#if AVALONIA
	[TestMethod]
	public void OpenOrRefresh_LeavesTheRowHoverBackgroundToTheHost_SoTheHoverOfTheThemeStays()
	{
		using OpenedPopup opened = Open();

		Assert.IsNull(FindRowHoverBackground(opened.Popup));
	}
#else
	[TestMethod]
	public void OpenOrRefresh_ResolvesTheRowHoverBackgroundToTransparent_SoTheLookOfARowStaysTheSame()
	{
		using OpenedPopup opened = Open();

		Assert.AreEqual(Colors.Transparent, ColorOf(FindRowHoverBackground(opened.Popup)));
	}
#endif

	[TestMethod]
	public void OpenOrRefresh_WithTheRowHoverBackgroundOverriddenOnTheHostWindow_ResolvesTheOverride()
	{
		Brush hover = new SolidColorBrush(Color.FromRgb(0x2A, 0x2D, 0x2E));

		using OpenedPopup opened = Open(configureHost: host => host.Resources[LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover] = hover);

		Assert.AreSame(hover, FindRowHoverBackground(opened.Popup));
	}

	[TestMethod]
	public void OpenOrRefresh_ThenASwitchToDark_RestylesTheOpenPopupWithoutAnotherOpen()
	{
		using OpenedPopup opened = Open();
		var frame = GetFrameElement(opened.Popup);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(frame.Background));

#if AVALONIA
		opened.Host.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		opened.Host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(opened.Host.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.IsTrue(IsShown(opened.Popup));
		Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(frame.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(GetForeground(opened.Popup)));
		Assert.AreEqual(Color.FromRgb(0x55, 0x55, 0x55), ColorOf(frame.BorderBrush));
	}

	private static object? FindRowHoverBackground(CompletionPopup popup)
	{
		var frame = GetFrameElement(popup);

#if AVALONIA
		return frame.TryFindResource(LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover, frame.ActualThemeVariant, out object? value)
			? value
			: null;
#else
		return frame.TryFindResource(LanguageFeaturesResourceKeys.CompletionPresenterRowBackgroundHover);
#endif
	}

	private static OpenedPopup Open(Action<HostWindow>? configureHost = null)
	{
		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController();

		configureHost?.Invoke(hosted.HostWindow);

		Assert.IsTrue(hosted.Completion.OpenOrRefresh([CreateItem("sample")], TextRange.FromBounds(0, 5)));

		CompletionPopup popup = hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

		return new OpenedPopup(Controller: hosted.Controller, Completion: hosted.Completion, Host: hosted.HostWindow, popup);
	}

	// Ends the session in the order the presenters ask for: the controller, the completion presenter, then the host window.
	private sealed record OpenedPopup(CompletionController Controller, CompletionPresenter Completion, HostWindow Host, CompletionPopup Popup)
		: IDisposable
	{
		public void Dispose()
		{
			Controller.Dispose();
			Completion.Dispose();
			Host.Dispose();
		}
	}
}
