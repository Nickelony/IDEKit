using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Answers every document highlight request with the ranges it was given, each marked as a read.</summary>
/// <param name="ranges">The occurrences to answer.</param>
internal sealed class FakeDocumentHighlightProvider(params TextRange[] ranges) : IDocumentHighlightProvider
{
	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return Task.FromResult<IReadOnlyList<DocumentHighlight>>([
			.. ranges.Select(range => new DocumentHighlight(range, DocumentHighlightKind.Read)),
		]);
	}
}
