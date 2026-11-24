#if AVALONIA
namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>The light bulb that <see cref="CodeActionMargin"/> draws, which both editor bindings parse into their own geometry.</summary>
internal static class CodeActionMarginIcon
{
	/// <summary>
	/// The path of the bulb in a box of 11 by 12 units, as filled shapes of one brush: the glass, which narrows to a neck, and the two bars
	/// of the screw base. The gaps between them are what make the base read as a screw, so no outline is needed.
	/// </summary>
	internal const string PathData = "M1.485,7 A4.4,4.4 0 1 1 9.515,7 L7,8.4 L4,8.4 Z M4,9 H7 V9.9 H4 Z M4.6,10.5 H6.4 V11.6 H4.6 Z";
}
