#if AVALONIA

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

#endif

/// <summary>Groups the presentation inputs of a <see cref="HoverPresenter"/>.</summary>
/// <remarks>
/// The look of the popup is a key of <see cref="LanguageFeaturesResourceKeys"/>
/// or a property of <see cref="FeaturePopupChrome"/>, and not an option.
/// </remarks>
public sealed record HoverPresentationOptions
{
	private readonly string _quickFixLabel = "Quick Fix...";

	/// <summary>The presentation with the defaults.</summary>
	public static HoverPresentationOptions Default { get; } = new();

	/// <summary>
	/// Whether the popup stays open while the pointer is over it; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// With <see langword="true"/>, a host's hover can hold links or text to select. With <see langword="false"/>,
	/// the popup closes once the pointer rests off the hovered text. The popup closes a short
	/// while after the pointer left both the text and the popup, and a pointer that moves from the text onto the popup
	/// within that while keeps it. Every hover decision that arrives while the pointer is over the popup leaves
	/// the popup as it is.
	/// </remarks>
	public bool KeepOpenOverPopup { get; init; }

	/// <summary>
	/// Whether the popup opens under the pointer, and not under the start of the hovered range;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// A popup anchored at the pointer stays where it opened when the view scrolls. A show before the pointer moved
	/// over the text area anchors at the range, because the pointer has no position yet.
	/// </remarks>
	public bool AnchorAtPointer { get; init; }

	/// <summary>
	/// The text of the row that opens the quick fixes of a diagnostic; defaults to <c>Quick Fix...</c>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	/// <remarks>
	/// A host that shows its interface in another language assigns the translated text. The row shows
	/// only when the presenter has <see cref="HoverQuickFixHooks"/>.
	/// </remarks>
	public string QuickFixLabel
	{
		get => _quickFixLabel;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_quickFixLabel = value;
		}
	}
}
