using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Nickelony.Toolkit.Theming.Avalonia;

/// <summary>
/// Picks the theme variant of an application so that a user who asks for high contrast gets the HighContrast variant.
/// </summary>
/// <remarks>
/// Fluent has no high-contrast variant, so a lookless control of this toolkit ships a <see cref="HighContrast"/> entry
/// beside its <c>Light</c> and <c>Dark</c> ones. A key that an entry lacks falls back to the <c>Dark</c> entry.
/// </remarks>
public static class ThemeVariantResolver
{
	/// <summary>
	/// The theme variant that selects the high-contrast palette of the lookless controls;
	/// it inherits <see cref="ThemeVariant.Dark"/>.
	/// </summary>
	public static ThemeVariant HighContrast { get; } = new("HighContrast", ThemeVariant.Dark);

	/// <summary>
	/// Returns <see cref="HighContrast"/> when the platform reports a high-contrast preference, and the requested
	/// variant otherwise.
	/// </summary>
	/// <param name="requested">
	/// The variant the application would use without a contrast preference, such as <see cref="ThemeVariant.Light"/>.
	/// </param>
	/// <param name="platformSettings">
	/// The settings of the platform, usually <c>Application.PlatformSettings</c>,
	/// or <see langword="null"/> for a platform that has none.
	/// </param>
	/// <returns>The variant to assign to <c>RequestedThemeVariant</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="requested"/> is <see langword="null"/>.</exception>
	public static ThemeVariant Resolve(ThemeVariant requested, IPlatformSettings? platformSettings)
	{
		ArgumentNullException.ThrowIfNull(requested);
		return Resolve(requested, platformSettings?.GetColorValues().ContrastPreference ?? ColorContrastPreference.NoPreference);
	}

	/// <summary>
	/// Assigns the resolved variant to <see cref="Application.RequestedThemeVariant"/> whenever the platform reports
	/// a changed preference.
	/// </summary>
	/// <param name="application">The application whose variant follows the preference.</param>
	/// <param name="requested">
	/// The variant the application uses without a contrast preference, such as <see cref="ThemeVariant.Light"/>.
	/// </param>
	/// <returns>A subscription that stops the following when disposed; the variant it assigned last stays.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="application"/> or <paramref name="requested"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The application takes the HighContrast variant while the user asks for high contrast, and leaves it afterwards.
	/// </remarks>
	/// <remarks>
	/// A host that changes its requested variant, for example from a theme menu, calls the method
	/// again with the new variant after it disposes the earlier subscription. The assignment runs on the UI thread,
	/// whichever thread raised the change.
	/// </remarks>
	public static IDisposable Follow(Application application, ThemeVariant requested)
	{
		ArgumentNullException.ThrowIfNull(application);
		ArgumentNullException.ThrowIfNull(requested);

		return Follow(application.PlatformSettings, requested, variant => application.RequestedThemeVariant = variant);
	}

	/// <summary>
	/// Assigns the resolved variant through <paramref name="assign"/> now and on every change that the settings report.
	/// </summary>
	internal static IDisposable Follow(IPlatformSettings? platformSettings, ThemeVariant requested, Action<ThemeVariant> assign)
	{
		var subscription = new Subscription(platformSettings, requested, assign);

		subscription.Apply();

		return subscription;
	}

	/// <summary>
	/// Returns <see cref="HighContrast"/> for a high-contrast preference, and the requested variant otherwise.
	/// </summary>
	internal static ThemeVariant Resolve(ThemeVariant requested, ColorContrastPreference contrastPreference) =>
		contrastPreference == ColorContrastPreference.High ? HighContrast : requested;

	private sealed class Subscription : IDisposable
	{
		private readonly IPlatformSettings? _platformSettings;
		private readonly ThemeVariant _requested;
		private readonly Action<ThemeVariant> _assign;

		private volatile bool _isDisposed;

		internal Subscription(IPlatformSettings? platformSettings, ThemeVariant requested, Action<ThemeVariant> assign)
		{
			_platformSettings = platformSettings;
			_requested = requested;
			_assign = assign;

			if (platformSettings is not null)
				platformSettings.ColorValuesChanged += HandleColorValuesChanged;
		}

		internal void Apply() => _assign(Resolve(_requested, _platformSettings));

		public void Dispose()
		{
			_isDisposed = true;

			if (_platformSettings is not null)
				_platformSettings.ColorValuesChanged -= HandleColorValuesChanged;
		}

		private void HandleColorValuesChanged(object? sender, PlatformColorValues e)
		{
			if (Dispatcher.UIThread.CheckAccess())
				ApplyUnlessDisposed();
			else
				Dispatcher.UIThread.Post(ApplyUnlessDisposed);
		}

		private void ApplyUnlessDisposed()
		{
			if (!_isDisposed)
				Apply();
		}
	}
}
