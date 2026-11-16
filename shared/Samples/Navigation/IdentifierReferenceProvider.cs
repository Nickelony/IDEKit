using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Answers a reference request with every whole-name occurrence of the name at the request offset.
/// </summary>
/// <remarks>The occurrences are those in the code of the document of the request, so a mention in a comment or a string is not a reference.</remarks>
internal sealed class IdentifierReferenceProvider : IReferenceProvider
{
	public Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;

		if (IdentifierScanner.FindName(text, request.SymbolOffset) is not { } token)
			return Task.FromResult<IReadOnlyList<ReferenceLocation>>([]);

		string name = token.GetText(text);
		TextRange? declaration = request.IncludeDeclaration ? null : DeclarationScanner.FindDeclaration(text, name);

		var lineMap = TextLineMap.Build(text);

		// The blanked text keeps every offset, so a range found in it addresses the same characters of the document.
		string code = DeclarationScanner.StripCommentsAndStrings(text);

		List<ReferenceLocation> references =
		[
			.. IdentifierScanner
				.FindOccurrences(code, name)
				.Where(occurrence => occurrence != declaration)
				.Select(occurrence => new ReferenceLocation(
					request.DocumentUri,
					new TextPositionRange(lineMap.GetPosition(occurrence.Offset), lineMap.GetPosition(occurrence.EndOffset))
				)),
		];

		return Task.FromResult<IReadOnlyList<ReferenceLocation>>(references);
	}
}
