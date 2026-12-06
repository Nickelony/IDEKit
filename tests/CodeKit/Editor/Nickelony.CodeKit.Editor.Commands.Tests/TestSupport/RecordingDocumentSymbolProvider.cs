using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// A document symbol provider that answers the symbols it was given, or no answer for <see langword="null"/>, and records
/// the requests it received.
/// </summary>
internal sealed class RecordingDocumentSymbolProvider(IReadOnlyList<DocumentSymbol>? symbols) : IDocumentSymbolProvider
{
	/// <summary>The requests in call order.</summary>
	public List<DocumentSymbolRequest> Requests { get; } = [];

	public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		Requests.Add(request);
		return Task.FromResult(symbols);
	}
}
