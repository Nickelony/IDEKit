using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif

/// <summary>
/// Groups what a host sets on the lens row that <see cref="CodeLensControllerFactory"/> draws, and the callback that reports the lenses on show.
/// </summary>
public sealed record CodeLensDisplayOptions
{
	/// <summary>The options the factory uses when the host passes none.</summary>
	public static CodeLensDisplayOptions Default { get; } = new();

	/// <summary>
	/// How a lens is drawn, or <see langword="null"/> for the text that takes the color
	/// of the key <see cref="LanguageFeaturesResourceKeys.CodeLensControllerFactoryLensForeground"/>.
	/// </summary>
	public TextRunStyle? Style { get; init; }

	/// <summary>
	/// Called on the thread of the text view with the lenses on show each time they change, or <see langword="null"/> to report nothing.
	/// </summary>
	/// <remarks>
	/// A failure of the callback is contained and logged by the controller, and the lenses stay on show.
	/// </remarks>
	public Action<IReadOnlyList<CodeLens>>? LensesShown { get; init; }
}