namespace Nickelony.CodeKit.LanguageFeatures.Navigation;

/// <summary>Resolves the declaration of a symbol in the current document context.</summary>
/// <remarks>
/// The request and its rules are those of <see cref="IDefinitionProvider"/>. A language distinguishes
/// a declaration from a definition when it declares a symbol in one place and defines it in another, such as a header
/// and its source file.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IDeclarationProvider
{
	/// <summary>Returns the declaration of the symbol the request names.</summary>
	/// <param name="request">The current document and symbol lookup request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The declaration location, or <see langword="null"/> when none can be resolved.</returns>
	Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default);
}
