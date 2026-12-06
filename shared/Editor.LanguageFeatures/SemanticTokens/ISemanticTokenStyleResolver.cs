using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif // AVALONIA

/// <summary>Resolves a semantic token to its visual style.</summary>
/// <remarks>
/// Implementations can use the token type
/// and modifiers with their own theme model, so the colorizer stays style-neutral. The colorizer calls the resolver
/// on the UI thread each time the text view draws a line that holds the token, so a resolver answers from the theme
/// it holds now, returns quickly and does not throw: an exception reaches the render pass. A host that changes
/// the theme redraws the text view to show it. Return a style without formatting when a token should not be styled.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface ISemanticTokenStyleResolver
{
	/// <summary>Returns the style that draws the token, or a style without formatting to leave it unstyled.</summary>
	/// <param name="token">The token to style.</param>
	TextRunStyle Resolve(SemanticToken token);
}
