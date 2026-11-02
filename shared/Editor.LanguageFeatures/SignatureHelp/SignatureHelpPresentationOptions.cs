#if AVALONIAEDIT
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Popups;
#else
using Nickelony.CodeKit.LanguageFeatures.Wpf.Popups;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SignatureHelp;

#endif

/// <summary>Groups the presentation inputs of a <see cref="SignatureHelpPresenter"/>.</summary>
/// <remarks>
/// The member rejects <see langword="null"/>, and the theme validates its own values when it is assigned, so a presentation that exists is valid.
/// </remarks>
public sealed record SignatureHelpPresentationOptions
{
	private readonly FeaturePopupTheme _theme = FeaturePopupTheme.Default;

	/// <summary>The presentation with the default popup theme.</summary>
	public static SignatureHelpPresentationOptions Default { get; } = new();

	/// <summary>The frame of the popup; defaults to <see cref="FeaturePopupTheme.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FeaturePopupTheme Theme
	{
		get => _theme;
		init => _theme = value ?? throw new ArgumentNullException(nameof(Theme));
	}
}
