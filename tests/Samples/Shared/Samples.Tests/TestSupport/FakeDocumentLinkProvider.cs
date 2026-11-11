using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every document link request with the links it was given.</summary>
/// <param name="links">The links to answer.</param>
internal sealed class FakeDocumentLinkProvider(params DocumentLink[] links) : IDocumentLinkProvider
{
	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DocumentLink>?>(links);
}
