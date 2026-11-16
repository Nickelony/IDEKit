using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.TextMate;
using Nickelony.CodeKit.Themes;
#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
#else
using System.Windows;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Gives a function name the function color of the theme in bold, and leaves every other token to the TextMate grammar.
/// </summary>
/// <remarks>The resolver applies until the theme is an imported one, whose semantic token styles style each token that one of their rules names.</remarks>
internal sealed class FunctionTokenStyleResolver : ISemanticTokenStyleResolver
{
	private TextRunStyle _functionStyle;
	private SemanticTokenStyleSet? _importedStyles;

	// The styles that the imported rules resolved, so a draw of a line converts each distinct style once; the colorizer calls on the UI thread.
	private readonly Dictionary<TextMateTokenStyle, TextRunStyle> _converted = [];

	/// <param name="theme">The theme whose function color the style takes.</param>
	internal FunctionTokenStyleResolver(SampleTheme theme) => ApplyTheme(theme);

	/// <summary>Takes the semantic styles or the function color of another theme.</summary>
	/// <remarks>
	/// The colorizer reads the new style each time the view draws a line that holds a styled token, so the host redraws
	/// the view.
	/// </remarks>
	internal void ApplyTheme(SampleTheme theme)
	{
		_functionStyle = CreateStyle(theme);
		_importedStyles = theme.SemanticStyles;

		_converted.Clear();
	}

	public TextRunStyle Resolve(SemanticToken token)
	{
		if (_importedStyles is null)
			return token.Type == SemanticTokenTypes.Function ? _functionStyle : default;

		TextMateTokenStyle style = _importedStyles.Resolve(token.Type, token.Modifiers);

		if (!style.HasFormatting)
			return default;

		if (!_converted.TryGetValue(style, out TextRunStyle converted))
			_converted[style] = converted = Convert(style);

		return converted;
	}

	private static TextRunStyle CreateStyle(SampleTheme theme) =>
		new(Foreground: theme.Function.ToBrush(), IsBold: true, IsItalic: false, TextDecorations: null);

	private static TextRunStyle Convert(TextMateTokenStyle style)
	{
		return new(
			Foreground: style.Foreground?.ToBrush(),
			IsBold: style.IsBold,
			IsItalic: style.IsItalic,

			TextDecorations: style.IsUnderline ? TextDecorations.Underline
				: style.IsStrikethrough ? TextDecorations.Strikethrough
				: null
		);
	}
}
