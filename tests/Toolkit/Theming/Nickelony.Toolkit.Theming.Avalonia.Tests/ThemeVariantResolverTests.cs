using System.Reflection;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Nickelony.Toolkit.Theming.Avalonia.Tests;

/// <summary>
/// Verifies that the HighContrast variant is chosen exactly when the platform asks for high contrast.
/// </summary>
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

	[TestMethod]
	public void Follow_AssignsTheVariantNow_TakesHighContrastWhenThePreferenceChangesToHigh_AndLeavesItWhenItChangesBack()
	{
		IPlatformSettings settings = SettingsProxy.Create(out SettingsProxy platform);
		var assigned = new List<ThemeVariant>();

		using IDisposable subscription = ThemeVariantResolver.Follow(settings, ThemeVariant.Light, assigned.Add);

		Assert.AreSequenceEqual([ThemeVariant.Light], assigned);

		platform.Change(ColorContrastPreference.High);

		Assert.AreSequenceEqual([ThemeVariant.Light, ThemeVariantResolver.HighContrast], assigned);

		platform.Change(ColorContrastPreference.NoPreference);

		Assert.AreSequenceEqual([ThemeVariant.Light, ThemeVariantResolver.HighContrast, ThemeVariant.Light], assigned);
	}

	[TestMethod]
	public void Follow_AfterTheSubscriptionIsDisposed_AssignsNothingMore()
	{
		IPlatformSettings settings = SettingsProxy.Create(out SettingsProxy platform);
		var assigned = new List<ThemeVariant>();

		ThemeVariantResolver.Follow(settings, ThemeVariant.Dark, assigned.Add).Dispose();

		platform.Change(ColorContrastPreference.High);

		Assert.AreSequenceEqual([ThemeVariant.Dark], assigned);
	}

	[TestMethod]
	public void Follow_ForAnApplication_AssignsTheRequestedVariantOfTheApplication()
	{
		Application application = Application.Current!;
		ThemeVariant before = application.RequestedThemeVariant!;

		try
		{
			using IDisposable subscription = ThemeVariantResolver.Follow(application, ThemeVariant.Dark);
			Assert.AreEqual(ThemeVariant.Dark, application.RequestedThemeVariant);
		}
		finally
		{
			application.RequestedThemeVariant = before;
		}
	}

	[TestMethod]
	public void Follow_ANullApplicationOrVariant_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ThemeVariantResolver.Follow(null!, ThemeVariant.Light));
		Assert.ThrowsExactly<ArgumentNullException>(() => ThemeVariantResolver.Follow(Application.Current!, null!));
	}

	// IPlatformSettings declares a member that no source can implement, so a runtime proxy stands in for the settings of a platform.
	public class SettingsProxy : DispatchProxy
	{
		private PlatformColorValues _values = new();
		private EventHandler<PlatformColorValues>? _changed;

		internal static IPlatformSettings Create(out SettingsProxy control)
		{
			IPlatformSettings settings = DispatchProxy.Create<IPlatformSettings, SettingsProxy>();
			control = (SettingsProxy)(object)settings;

			return settings;
		}

		internal void Change(ColorContrastPreference preference)
		{
			_values = new PlatformColorValues { ContrastPreference = preference };
			_changed?.Invoke(this, _values);
		}

		/// <inheritdoc/>
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			switch (targetMethod?.Name)
			{
				case "GetColorValues":
					return _values;

				case "add_ColorValuesChanged":
					_changed += (EventHandler<PlatformColorValues>?)args![0];
					return null;

				case "remove_ColorValuesChanged":
					_changed -= (EventHandler<PlatformColorValues>?)args![0];
					return null;

				default:
					return null;
			}
		}
	}
}
