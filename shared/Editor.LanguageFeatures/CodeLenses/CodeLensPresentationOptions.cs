using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif // AVALONIA

/// <summary>
/// Groups what a host sets on the lens row that <see cref="CodeLensControllerFactory"/> draws, and the callback
/// that reports the lenses on show.
/// </summary>
public sealed record CodeLensPresentationOptions
{
	private const double MaxFontScale = 2.0;

	private readonly double _fontScale = 0.9;

	/// <summary>The options the factory uses when the host passes none.</summary>
	public static CodeLensPresentationOptions Default { get; } = new();

	/// <summary>
	/// How a lens is drawn, or <see langword="null"/> for the text that takes the color
	/// of the key <see cref="LanguageFeaturesResourceKeys.CodeLensControllerFactoryLensForeground"/>.
	/// </summary>
	public TextRunStyle? Style { get; init; }

	/// <summary>The size of the lens text as a multiple of the editor's font size; defaults to <c>0.9</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, not finite, or above <c>2</c>.
	/// </exception>
	/// <remarks>
	/// The lens row is as tall as the scaled text needs and never shorter than the editor's line height times
	/// this scale or the line spacing floor of Visual Studio Code applied to the scaled font size, so a smaller scale
	/// gives a smaller row. The text is centered in its row.
	/// </remarks>
	public double FontScale
	{
		get => _fontScale;
		init =>
			_fontScale =
				double.IsFinite(value) && value is > 0.0 and <= MaxFontScale
					? value
					: throw new ArgumentOutOfRangeException(
						nameof(FontScale),
						value,
						$"The value must be finite, greater than zero and at most {MaxFontScale}."
					);
	}

	/// <summary>
	/// The source of the font family of the lens text, or <see langword="null"/> or blank for the font family
	/// of the editor.
	/// </summary>
	/// <remarks>
	/// The value is a font family source string (for example <c>Segoe UI</c>) that the binding passes
	/// to its own <c>FontFamily</c> constructor.
	/// </remarks>
	public string? FontFamily { get; init; }

	/// <summary>
	/// Called on the thread of the text view with the lenses on show each time they change,
	/// or <see langword="null"/> to report nothing.
	/// </summary>
	/// <remarks>
	/// A failure of the callback is contained and logged by the controller, and the lenses stay on show.
	/// </remarks>
	public Action<IReadOnlyList<CodeLens>>? LensesShown { get; init; }
}
