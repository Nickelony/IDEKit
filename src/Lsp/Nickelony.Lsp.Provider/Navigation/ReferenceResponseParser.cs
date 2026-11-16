using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class ReferenceResponseParser
{
	/// <summary>Parses reference locations from an LSP references response.</summary>
	/// <param name="response">The references response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="authority">What a location URI with a remote authority becomes.</param>
	/// <param name="positions">
	/// Converts the ranges of the locations to the host's line numbering, or <see langword="null"/> to keep
	/// the server's positions.
	/// </param>
	/// <returns>The resolved reference locations, or an empty list when none are available.</returns>
	/// <remarks>
	/// Entries with an unresolvable
	/// URI or an unusable range are dropped individually; the remaining references stay usable, so a malformed entry
	/// under-reports the reference list instead of failing it. A reference in a document that is no file keeps its URI,
	/// whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>.
	/// </remarks>
	internal static IReadOnlyList<ReferenceLocation> Parse(
		IReadOnlyList<LocationPayload>? response,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		ServerLineMapCache? positions = null
	)
	{
		if (response is not { Count: > 0 })
			return [];

		var locations = new List<ReferenceLocation>();

		for (int i = 0; i < response.Count; i++)
		{
			LocationPayload referenceLocation = response[i];

			if (
				!DocumentUri.TryParse(referenceLocation.Uri, authority, out DocumentUri? documentUri)
				|| !ProtocolRangeConversion.TryGetTextPositionRange(referenceLocation.Range, out TextPositionRange range)
			)
			{
				continue;
			}

			locations.Add(new ReferenceLocation(documentUri, positions?.ToHost(documentUri, range) ?? range));
		}

		return locations;
	}
}
