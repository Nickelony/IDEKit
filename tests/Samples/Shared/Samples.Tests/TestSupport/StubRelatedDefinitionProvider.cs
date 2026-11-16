using Nickelony.CodeKit.LanguageFeatures.Navigation;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Answers every type definition, declaration and implementation request with the locations it was given.
/// </summary>
/// <param name="single">
/// The answer of the type definition and declaration requests, or <see langword="null"/> for none.
/// </param>
/// <param name="many">The answer of the implementation requests.</param>
internal sealed class StubRelatedDefinitionProvider(DefinitionLocation? single = null, IReadOnlyList<DefinitionLocation>? many = null)
	: ITypeDefinitionProvider,
		IDeclarationProvider,
		IImplementationProvider
{
	public Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(single);

	public Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(single);

	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		return Task.FromResult(many ?? []);
	}
}
