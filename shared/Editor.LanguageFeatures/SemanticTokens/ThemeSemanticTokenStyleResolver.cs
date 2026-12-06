using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.TextMate;
using Nickelony.CodeKit.ColorThemes;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>Resolves a semantic token to the style that a <see cref="SemanticTokenStyleSet"/> gives it.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The set decides the style of a token from its type and modifiers,
/// as <see cref="SemanticTokenStyleSet.Resolve(string, IReadOnlyList{string}?, string?)"/> says; this type converts
/// the neutral result to the brush and the text decorations of the engine through a <see cref="TextRunStyleCache"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A token that no rule of the set styles resolves to a style without formatting, so the colors of the TextMate grammar
/// show through.
/// </description>
/// </item>
/// <item>
/// <description>
/// Styles that resolve to the same color and traits share one brush and one decoration collection, so no token gets
/// a brush of its own.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host that switches themes assigns the <see cref="Styles"/> of the new theme and redraws the text view,
/// because the colorizer asks for the style each time it draws a line.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ThemeSemanticTokenStyleResolver : ISemanticTokenStyleResolver
{
	private readonly TextRunStyleCache _runStyles = new();

	private SemanticTokenStyleSet _styles;

	/// <param name="styles">
	/// The styles that the <c>semanticTokenColors</c> of the color theme give to semantic tokens.
	/// </param>
	/// <param name="languageId">
	/// The language of the documents that the colorizer styles, or <see langword="null"/> when it is not known;
	/// a rule of the set that names a language never matches then.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
	public ThemeSemanticTokenStyleResolver(SemanticTokenStyleSet styles, string? languageId = null)
	{
		ArgumentNullException.ThrowIfNull(styles);

		_styles = styles;
		LanguageId = languageId;
	}

	/// <summary>The styles that resolve the tokens; assign those of another theme to restyle the tokens.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The assignment takes effect when the text view next draws a line, so the host redraws the text view.
	/// </remarks>
	public SemanticTokenStyleSet Styles
	{
		get => _styles;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_styles = value;
		}
	}

	/// <summary>The language of the styled documents, or <see langword="null"/> when it is not known.</summary>
	/// <remarks>
	/// <para>
	/// A rule of the set that names a language never matches while the language is <see langword="null"/>.
	/// </para>
	/// <para>
	/// The assignment takes effect when the text view next draws a line, so the host redraws the text view.
	/// </para>
	/// </remarks>
	public string? LanguageId { get; set; }

	/// <inheritdoc/>
	public TextRunStyle Resolve(SemanticToken token)
	{
		ArgumentNullException.ThrowIfNull(token);

		TokenStyle style = _styles.Resolve(token.Type, token.Modifiers, LanguageId);

		return _runStyles.GetOrAdd(style.Foreground, style.IsBold, style.IsItalic, style.IsUnderline, style.IsStrikethrough);
	}
}
