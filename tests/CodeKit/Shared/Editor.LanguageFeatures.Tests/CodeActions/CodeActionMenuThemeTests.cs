using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the look of the code-action menu: the Light values of its keys, a host override of a key and a switch of the theme variant.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeActionMenuThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIAEDIT
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	[TestMethod]
	public void TryOpenMenu_GivesTheMenuTheLightValuesOfItsKeys()
	{
		using var host = CreateHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Open(controller, presenter);

		ContextMenu menu = host.Menus[^1];

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(menu.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(menu.Foreground));
		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(menu.BorderBrush));
	}

	[TestMethod]
	public void TryOpenMenu_WithAKeyOverriddenOnTheHostWindow_TakesTheOverride()
	{
		using var host = CreateHost();

		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		host.HostWindow.Resources[LanguageFeaturesResourceKeys.CodeActionPresenterMenuBackground] = background;

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Open(controller, presenter);

		Assert.AreSame(background, host.Menus[^1].Background);
	}

	[TestMethod]
	public void TryOpenMenu_ThenASwitchToDark_RestylesTheOpenMenu()
	{
		using var host = CreateHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Open(controller, presenter);

		ContextMenu menu = host.Menus[^1];

#if AVALONIAEDIT
		host.HostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		host.HostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(host.HostWindow.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.IsTrue(presenter.IsMenuOpen);
		Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), ColorOf(menu.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(menu.Foreground));
		Assert.AreEqual(Color.FromRgb(0x55, 0x55, 0x55), ColorOf(menu.BorderBrush));

		presenter.CloseMenu();
	}

#if !AVALONIAEDIT
	// The platform menu draws a gutter for icons in a fixed color, which would stay light on a dark menu, so the keyed style replaces its template.
	[TestMethod]
	public void TryOpenMenu_DrawsNoGutterOfThePlatformMenu()
	{
		using var host = CreateHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		Open(controller, presenter);

		ContextMenu menu = host.Menus[^1];

		Assert.IsTrue(MenuTemplateTestHelpers.ShowsOnlyItems(menu), "The platform template wraps the items in a grid that draws the gutter.");

		presenter.CloseMenu();
	}

#endif // !AVALONIAEDIT

	private static CodeActionPresenterTestHost CreateHost()
	{
		return new()
		{
			RequestCodeActionsAsync = static (_, _) => Task.FromResult<IReadOnlyList<CodeAction>>([CodeActionPresenterTestHost.CreateItem("Fix it")]),
		};
	}

	private static void Open(CodeActionController controller, CodeActionPresenter presenter)
	{
		CodeActionPresenterTestHost.RunToCompletion(controller.RequestAsync());
		Assert.IsTrue(presenter.TryOpenMenu());
	}
}
