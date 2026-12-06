namespace Nickelony.CodeKit.LanguageFeatures.Navigation;

/// <summary>Resolves the implementations of a symbol in the current document context.</summary>
/// <remarks>
/// The request and its rules are those of <see cref="IDefinitionProvider"/>. An abstract member or an interface
/// has any number of implementations, so the answer is a list that a host shows when it holds more than one location.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IImplementationProvider
{
	/// <summary>Returns the implementations of the symbol the request names.</summary>
	/// <param name="request">The current document and symbol lookup request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The implementation locations, or an empty list when none can be resolved.</returns>
	Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default);
}
