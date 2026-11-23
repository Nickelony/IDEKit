#if AVALONIA
namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else
namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIA

/// <summary>
/// The events of the editor that close a feature popup, besides the ones every popup closes on: Esc, the focus loss
/// of the text area, the deactivation of its window and a replaced document.
/// </summary>
[Flags]
internal enum FeaturePopupDismissalKinds
{
	/// <summary>The popup closes on none of the events below.</summary>
	None = 0,

	/// <summary>Any change of the document's text, whether typed, pasted or applied from another view.</summary>
	TextChange = 1,

	/// <summary>A move of the caret after the popup opened.</summary>
	CaretMove = 2,

	/// <summary>A scroll of the text view that changed its offset, so the popup does not follow the text.</summary>
	Scroll = 4,

	/// <summary>A press of a pointer button in the text area; a press in the popup never reaches it.</summary>
	PointerPress = 8,
}
