using Avalonia.Platform;
using Avalonia.Styling;

namespace Nickelony.Toolkit.Theming.Avalonia;

/// <summary>Picks the theme variant of an application so that a user who asks for high contrast gets the HighContrast variant.</summary>
/// <remarks>
/// Fluent has no high-contrast variant, so a lookless control of this toolkit ships a <see cref="HighContrast"/> entry beside its <c>Light</c>
/// and <c>Dark</c> ones. A key that an entry lacks falls back to the <c>Dark</c> entry.
/// </remarks>
public static class ThemeVariantResolver
{
	/// <summary>
	/// The theme variant that selects the high-contrast palette of the lookless controls; it inherits <see cref="ThemeVariant.Dark"/>.
	/// </summary>
	public static ThemeVariant HighContrast { get; } = new("HighContrast", ThemeVariant.Dark);

	/// <summary>
	/// Returns <see cref="HighContrast"/> when the platform reports a high-contrast preference, and the requested variant otherwise.
	/// </summary>
	/// <param name="requested">The variant the application would use without a contrast preference, such as <see cref="ThemeVariant.Light"/>.</param>
	/// <param name="platformSettings">
	/// The settings of the platform, usually <c>Application.PlatformSettings</c>, or <see langword="null"/> for a platform that has none.
	/// </param>
	/// <returns>The variant to assign to <c>RequestedThemeVariant</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="requested"/> is <see langword="null"/>.</exception>
	public static ThemeVariant Resolve(ThemeVariant requested, IPlatformSettings? platformSettings)
	{
		ArgumentNullException.ThrowIfNull(requested);
		return Resolve(requested, platformSettings?.GetColorValues().ContrastPreference ?? ColorContrastPreference.NoPreference);
	}

	/// <summary>Returns <see cref="HighContrast"/> for a high-contrast preference, and the requested variant otherwise.</summary>
	internal static ThemeVariant Resolve(ThemeVariant requested, ColorContrastPreference contrastPreference) =>
		contrastPreference == ColorContrastPreference.High ? HighContrast : requested;
}
