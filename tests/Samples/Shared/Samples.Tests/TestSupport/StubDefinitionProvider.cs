using Nickelony.CodeKit.LanguageFeatures.Navigation;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every definition request with the location it was given.</summary>
/// <param name="location">The answer, or <see langword="null"/> for a provider that finds no definition.</param>
internal sealed class StubDefinitionProvider(DefinitionLocation? location) : IDefinitionProvider
{
	public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(location);
}
