namespace Nickelony.CodeKit.LanguageFeatures.Navigation;

/// <summary>Resolves the location of the type of a symbol in the current document context.</summary>
/// <remarks>
/// The request and its rules are those of <see cref="IDefinitionProvider"/>: a provider that resolves
/// by position reads <see cref="DefinitionRequest.SymbolOffset"/>, one that resolves by name returns
/// <see langword="null"/> for a blank name, and the call observes the supplied cancellation token.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ITypeDefinitionProvider
{
	/// <summary>Returns the location of the type of the symbol the request names.</summary>
	/// <param name="request">The current document and symbol lookup request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The location of the type, or <see langword="null"/> when none can be resolved.</returns>
	Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default);
}
