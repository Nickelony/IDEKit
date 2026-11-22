using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif // AVALONIA

/// <summary>
/// Resolves TextMate token scopes into <see cref="TextRunStyle"/> instances using a <see cref="TextMateTokenTheme"/>.
/// </summary>
/// <remarks>
/// The selector matching, the rule ranking, and the theme value
/// conventions are those of <see cref="TextMateScopeResolver"/>, which this type wraps; this type converts the neutral
/// result to the toolkit's brush and text decorations through a <see cref="TextRunStyleCache"/>. Styles that resolve
/// to the same color and traits share one brush and one decoration collection, and one resolver can be shared
/// by several editors and threads.
/// </remarks>
internal sealed class TextMateThemeStyleResolver
{
	private readonly TextMateScopeResolver _scopeResolver;
	private readonly TextRunStyleCache _runStyles = new();

	/// <param name="theme">The token theme whose rules drive style resolution.</param>
	/// <param name="logger">An optional logger that reports theme rules the resolver cannot apply.</param>
	internal TextMateThemeStyleResolver(TextMateTokenTheme theme, ILogger? logger = null) =>
		_scopeResolver = new TextMateScopeResolver(theme, logger);

	/// <summary>Resolves the visual style for a token's scope sequence.</summary>
	/// <param name="scopes">The token scopes to resolve, ordered from the root scope to the innermost scope.</param>
	/// <returns>
	/// The resolved style, or the shared <see cref="TextRunStyle.Empty"/> value when <paramref name="scopes"/>
	/// is <see langword="null"/> or empty.
	/// </returns>
	/// <exception cref="ArgumentException">The scope list contains a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// The method is safe to call from any thread and returns an immutable style that is shared by all tokens
	/// whose scope sequence resolves to it.
	/// </remarks>
	internal TextRunStyle Resolve(IReadOnlyList<string>? scopes)
	{
		TextMateTokenStyle style = _scopeResolver.Resolve(scopes);
		return _runStyles.GetOrAdd(style.Foreground, style.IsBold, style.IsItalic, style.IsUnderline, style.IsStrikethrough);
	}
}
