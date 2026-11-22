using System.Collections.Concurrent;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.TextMate;
using Nickelony.CodeKit.Themes;
#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>Resolves a semantic token to the style that a <see cref="SemanticTokenStyleSet"/> gives it.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The set decides the style of a token from its type and modifiers, as
/// <see cref="SemanticTokenStyleSet.Resolve(string, IReadOnlyList{string}?, string?)"/> says; this type converts the
/// neutral result to the brush and the text decorations of the engine.
/// </description>
/// </item>
/// <item>
/// <description>
/// A token that no rule of the set styles resolves to a style without formatting, so the colors of the TextMate
/// grammar show through.
/// </description>
/// </item>
/// <item>
/// <description>
/// Styles that resolve to the same color and traits share one brush and one decoration collection, so the
/// colorizer draws many tokens without allocating.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host that switches themes assigns the <see cref="Styles"/> of the new theme and redraws the text view, because the
/// colorizer asks for the style each time it draws a line.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ThemeSemanticTokenStyleResolver : ISemanticTokenStyleResolver
{
	private static readonly TextDecorationCollection s_underlineDecorations = CloneTextDecorations(TextDecorations.Underline);
	private static readonly TextDecorationCollection s_strikethroughDecorations = CloneTextDecorations(TextDecorations.Strikethrough);
	private static readonly TextDecorationCollection s_underlineAndStrikethroughDecorations = CreateCombinedDecorations();

	// The distinct neutral styles of a theme are few (its colors times its trait combinations), so the table needs no bound.
	private readonly ConcurrentDictionary<TextMateTokenStyle, TextRunStyle> _runStyles = new();

	private SemanticTokenStyleSet _styles;

	/// <param name="styles">The styles that the <c>semanticTokenColors</c> of the color theme give to semantic tokens.</param>
	/// <param name="languageId">
	/// The language of the documents that the colorizer styles, or <see langword="null"/> when it is not known; a rule of
	/// the set that names a language never matches then.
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
	/// <remarks>A rule of the set that names a language never matches while the language is <see langword="null"/>.</remarks>
	public string? LanguageId { get; set; }

	/// <inheritdoc/>
	public TextRunStyle Resolve(SemanticToken token)
	{
		ArgumentNullException.ThrowIfNull(token);

		TextMateTokenStyle style = _styles.Resolve(token.Type, token.Modifiers, LanguageId);

		return style.HasFormatting ? _runStyles.GetOrAdd(style, ConvertStyle) : TextRunStyle.Empty;
	}

	private static TextRunStyle ConvertStyle(TextMateTokenStyle style)
	{
		Brush? foreground = style.Foreground is { } color ? color.ToBrush() : null;

		return new TextRunStyle(
			foreground,
			IsBold: style.IsBold,
			IsItalic: style.IsItalic,
			TextDecorations: CreateTextDecorations(style.IsUnderline, style.IsStrikethrough)
		);
	}

	private static TextDecorationCollection? CreateTextDecorations(bool isUnderline, bool isStrikethrough)
	{
		return (isUnderline, isStrikethrough) switch
		{
			(true, true) => s_underlineAndStrikethroughDecorations,
			(true, false) => s_underlineDecorations,
			(false, true) => s_strikethroughDecorations,
			_ => null,
		};
	}

	private static TextDecorationCollection CreateCombinedDecorations()
	{
		var decorations = new TextDecorationCollection();

		foreach (TextDecoration decoration in s_underlineDecorations)
			decorations.Add(decoration);

		foreach (TextDecoration decoration in s_strikethroughDecorations)
			decorations.Add(decoration);

#if !AVALONIA
		decorations.Freeze();
#endif
		return decorations;
	}

	private static TextDecorationCollection CloneTextDecorations(TextDecorationCollection source)
	{
#if AVALONIA
		// The decoration collection is a plain list with no freeze or clone; copy it so the shared
		// value is owned by this type instead of aliasing the toolkit's static instance.
		var clone = new TextDecorationCollection(source);
#else
		TextDecorationCollection clone = source.Clone();
		clone.Freeze();
#endif
		return clone;
	}
}
