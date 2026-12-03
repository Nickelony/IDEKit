using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.ColorThemes;
#if AVALONIA
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
#else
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
	private readonly ThemeSemanticTokenStyleResolver _importedResolver = new(SemanticTokenStyleSet.Empty);

	private bool _hasImportedStyles;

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
		_hasImportedStyles = theme.SemanticTokenStyles is not null;

		if (theme.SemanticTokenStyles is { } styles)
			_importedResolver.Styles = styles;
	}

	public TextRunStyle Resolve(SemanticToken token)
	{
		if (_hasImportedStyles)
			return _importedResolver.Resolve(token);

		return token.Type == SemanticTokenTypes.Function ? _functionStyle : default;
	}

	private static TextRunStyle CreateStyle(SampleTheme theme) =>
		new(Foreground: theme.Function.ToBrush(), IsBold: true, IsItalic: false, TextDecorations: null);
}
