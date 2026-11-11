using Nickelony.CodeKit.LanguageFeatures.DocumentColors;

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;

#endif

/// <summary>Carries the color whose swatch the user clicked.</summary>
public sealed class ColorActivatedEventArgs : EventArgs
{
	/// <param name="color">The color whose swatch the user clicked.</param>
	public ColorActivatedEventArgs(DocumentColor color) => Color = color;

	/// <summary>The color whose swatch the user clicked, as the provider listed it.</summary>
	public DocumentColor Color { get; }
}
