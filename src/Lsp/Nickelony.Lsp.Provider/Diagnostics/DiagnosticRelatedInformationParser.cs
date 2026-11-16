using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Maps the related locations of a diagnostic payload to the shared <see cref="DiagnosticRelatedInformation"/> model.
/// </summary>
internal static class DiagnosticRelatedInformationParser
{
	/// <summary>Maps the related locations of one diagnostic.</summary>
	/// <param name="payloads">The related locations the server sent, or <see langword="null"/> for none.</param>
	/// <param name="documentUri">
	/// The document of the diagnostic, whose spelling replaces the URI of a location that names the same document,
	/// or <see langword="null"/> to keep every URI as the server named it.
	/// </param>
	/// <param name="context">How a location URI is read and how its range is counted.</param>
	/// <param name="positions">
	/// The conversion pass of the response, which holds the line map of each document the locations name.
	/// </param>
	/// <returns>The mapped locations in the server's order, or an empty list when none is usable.</returns>
	/// <remarks>
	/// An entry with an unresolvable URI or an unusable range is dropped on its own, so a malformed entry under-reports
	/// the list and never drops the diagnostic.
	/// </remarks>
	internal static IReadOnlyList<DiagnosticRelatedInformation> Parse(
		IReadOnlyList<Protocol.DiagnosticRelatedInformationPayload>? payloads,
		DocumentUri? documentUri,
		RelatedInformationContext context,
		ServerLineMapCache positions
	)
	{
		if (payloads is not { Count: > 0 })
			return [];

		List<DiagnosticRelatedInformation> related = new(payloads.Count);

		foreach (Protocol.DiagnosticRelatedInformationPayload payload in payloads)
		{
			if (
				payload.Location is not { } location
				|| !DocumentUri.TryParse(location.Uri, context.Authority, out DocumentUri? locationUri)
				|| !ProtocolRangeConversion.TryGetTextPositionRange(location.Range, out TextPositionRange range)
			)
			{
				continue;
			}

			TextPositionRange hostRange = positions.ToHost(locationUri, range);
			DocumentUri shownUri = documentUri is not null && context.Comparer.Equals(locationUri, documentUri) ? documentUri : locationUri;

			related.Add(new DiagnosticRelatedInformation(shownUri, hostRange, payload.Message ?? string.Empty));
		}

		return related;
	}
}
