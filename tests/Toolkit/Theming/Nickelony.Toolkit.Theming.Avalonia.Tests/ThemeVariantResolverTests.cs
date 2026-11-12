using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Nickelony.Toolkit.Theming.Avalonia.Tests;

/// <summary>Verifies that the HighContrast variant is chosen exactly when the platform asks for high contrast.</summary>
[TestClass]
public sealed class ThemeVariantResolverTests
{
	[TestMethod]
	public void HighContrast_InheritsTheDarkVariant_SoAKeyItLacksFallsBackToDark()
	{
		Assert.AreEqual("HighContrast", ThemeVariantResolver.HighContrast.Key);
		Assert.AreEqual(ThemeVariant.Dark, ThemeVariantResolver.HighContrast.InheritVariant);
	}

	[TestMethod]
	public void Resolve_WithAHighContrastPreference_ReturnsHighContrastWhateverWasRequested()
	{
		Assert.AreSame(ThemeVariantResolver.HighContrast, ThemeVariantResolver.Resolve(ThemeVariant.Light, ColorContrastPreference.High));
		Assert.AreSame(ThemeVariantResolver.HighContrast, ThemeVariantResolver.Resolve(ThemeVariant.Dark, ColorContrastPreference.High));
	}

	[TestMethod]
	public void Resolve_WithNoContrastPreference_ReturnsTheRequestedVariant()
	{
		Assert.AreEqual(ThemeVariant.Light, ThemeVariantResolver.Resolve(ThemeVariant.Light, ColorContrastPreference.NoPreference));
		Assert.AreEqual(ThemeVariant.Dark, ThemeVariantResolver.Resolve(ThemeVariant.Dark, ColorContrastPreference.NoPreference));
	}

	[TestMethod]
	public void Resolve_WithoutPlatformSettings_ReturnsTheRequestedVariant() =>
		Assert.AreEqual(ThemeVariant.Dark, ThemeVariantResolver.Resolve(ThemeVariant.Dark, platformSettings: null));

	[TestMethod]
	public void Resolve_WithTheSettingsOfTheHeadlessPlatform_ReturnsTheRequestedVariant() =>
		Assert.AreEqual(ThemeVariant.Light, ThemeVariantResolver.Resolve(ThemeVariant.Light, Application.Current!.PlatformSettings));

	[TestMethod]
	public void Resolve_ANullRequestedVariant_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => ThemeVariantResolver.Resolve(null!, platformSettings: null));
}
