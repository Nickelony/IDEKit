using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
#else
using Nickelony.CodeKit.Editor.Wpf.Rendering;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;

#endif

/// <summary>Resolves a semantic token to its visual style.</summary>
/// <remarks>
/// Implementations can use the token type and modifiers with their own theme model, so the colorizer stays style-neutral. The resolver runs
/// synchronously while the colorizer builds or rebuilds its styled map. A resolver that throws aborts the current token application:
/// the colorizer keeps its currently applied styling in effect, and the caller can retry the push once the resolver configuration is fixed.
/// Return a style without formatting when a token should not be styled.
/// </remarks>
public interface ISemanticTokenStyleResolver
{
	TextRunStyle Resolve(SemanticToken token);
}
