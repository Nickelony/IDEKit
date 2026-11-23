using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers the write of an imported color map into the keys of the language features.</summary>
[STATestClass]
public sealed class LanguageFeaturesThemeColorTests
{
	private static Color ColorOf(object? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

#if AVALONIA
	private static IResourceDictionary CreateResources() => new ResourceDictionary();
#else
	private static ResourceDictionary CreateResources() => [];
#endif

	[TestMethod]
	public void Apply_TheNamesOfTheKeysBesideTheEditor_WriteASolidBrushUnderEachKey()
	{
		var resources = CreateResources();

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor>
			{
				[nameof(LanguageFeaturesResourceKeys.BreadcrumbBarBackground)] = ArgbColor.FromRgb(0x10, 0x20, 0x30),
				[nameof(LanguageFeaturesResourceKeys.StickyScrollStripBackground)] = ArgbColor.FromRgb(0x20, 0x30, 0x40),
				[nameof(LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground)] = ArgbColor.FromRgb(0x3F, 0xA9, 0xF5),
				[nameof(LanguageFeaturesResourceKeys.CompletionPresenterPopupBackground)] = ArgbColor.FromRgb(0x40, 0x50, 0x60),
			}
		);

		Assert.AreEqual(Color.FromRgb(0x10, 0x20, 0x30), ColorOf(resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground]));
		Assert.AreEqual(Color.FromRgb(0x20, 0x30, 0x40), ColorOf(resources[LanguageFeaturesResourceKeys.StickyScrollStripBackground]));
		Assert.AreEqual(Color.FromRgb(0x3F, 0xA9, 0xF5), ColorOf(resources[LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground]));
		Assert.AreEqual(Color.FromRgb(0x40, 0x50, 0x60), ColorOf(resources[LanguageFeaturesResourceKeys.CompletionPresenterPopupBackground]));
	}

	[TestMethod]
	public void Dispose_RemovesTheKeysOfTheLanguageFeaturesThatTheWriteAdded()
	{
		var resources = CreateResources();

		IDisposable lease = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor> { [nameof(LanguageFeaturesResourceKeys.BreadcrumbBarForeground)] = ArgbColor.White }
		);

		Assert.HasCount(1, resources);

		lease.Dispose();

		Assert.HasCount(0, resources);
	}

	[TestMethod]
	public void Apply_AThemeThatNamesNoKeyBesideTheEditor_LeavesTheBrushesOfTheHostAlone()
	{
		var resources = CreateResources();
		Brush breadcrumb = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush hover = new SolidColorBrush(Color.FromRgb(4, 5, 6));
		resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground] = breadcrumb;
		resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground] = hover;

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor> { ["EditorSurfaceBackground"] = ArgbColor.Black }
		);

		Assert.AreSame(breadcrumb, resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground]);
		Assert.AreSame(hover, resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground]);
	}

	[TestMethod]
	public void Apply_ThemesThatNameTheKeysAndThatDoNot_ChangeThemAndReturnThemToTheHost()
	{
		var resources = CreateResources();
		Brush breadcrumb = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		Brush hover = new SolidColorBrush(Color.FromRgb(4, 5, 6));
		resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground] = breadcrumb;
		resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground] = hover;

		IDisposable naming = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor>
			{
				[nameof(LanguageFeaturesResourceKeys.BreadcrumbBarBackground)] = ArgbColor.FromRgb(0x10, 0x20, 0x30),
				[nameof(LanguageFeaturesResourceKeys.FeaturePopupChromeBackground)] = ArgbColor.FromRgb(0x20, 0x30, 0x40),
			}
		);

		Assert.AreEqual(Color.FromRgb(0x10, 0x20, 0x30), ColorOf(resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground]));
		Assert.AreEqual(Color.FromRgb(0x20, 0x30, 0x40), ColorOf(resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground]));

		naming.Dispose();

		using IDisposable _ = EditorThemeColorApplier.Apply(
			resources,
			new Dictionary<string, ArgbColor> { ["EditorSurfaceBackground"] = ArgbColor.Black }
		);

		Assert.AreSame(breadcrumb, resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground]);
		Assert.AreSame(hover, resources[LanguageFeaturesResourceKeys.FeaturePopupChromeBackground]);
	}
}
