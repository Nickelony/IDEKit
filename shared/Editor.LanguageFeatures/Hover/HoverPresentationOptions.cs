#if AVALONIAEDIT
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Popups;
#else
using Nickelony.CodeKit.LanguageFeatures.Wpf.Popups;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif

/// <summary>Groups the presentation inputs of a <see cref="HoverPresenter"/>.</summary>
/// <remarks>
/// The member rejects <see langword="null"/>, and the theme validates its own values when it is assigned, so a presentation that exists is valid.
/// </remarks>
public sealed record HoverPresentationOptions
{
	private readonly FeaturePopupTheme _theme = FeaturePopupTheme.Default;

	/// <summary>The presentation with the default popup theme.</summary>
	public static HoverPresentationOptions Default { get; } = new();

	/// <summary>The frame of the popup; defaults to <see cref="FeaturePopupTheme.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FeaturePopupTheme Theme
	{
		get => _theme;
		init => _theme = value ?? throw new ArgumentNullException(nameof(Theme));
	}

	/// <summary>
	/// Whether the popup stays open while the pointer is over it, so a host's hover can hold links or text to select;
	/// defaults to <see langword="false"/>, which closes the popup once the pointer rests off the hovered text.
	/// </summary>
	/// <remarks>
	/// The popup closes a short while after the pointer left both the text and the popup, and a pointer that moves from the text onto the popup
	/// within that while keeps it. Every hover decision that arrives while the pointer is over the popup leaves the popup as it is.
	/// </remarks>
	public bool KeepOpenOverPopup { get; init; }

	/// <summary>
	/// Whether the popup opens under the pointer, and not under the start of the hovered range; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A popup anchored at the pointer stays where it opened when the view scrolls. A show before the pointer moved over the text area anchors
	/// at the range, because the pointer has no position yet.
	/// </remarks>
	public bool AnchorAtPointer { get; init; }
}
