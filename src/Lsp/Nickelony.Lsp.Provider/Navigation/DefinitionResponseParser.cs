using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class DefinitionResponseParser
{
	/// <summary>Parses a definition location from an LSP definition response.</summary>
	/// <param name="response">The definition response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="authority">What a location URI with a remote authority becomes.</param>
	/// <param name="positions">
	/// Converts the ranges of the targets to the host's line numbering, or <see langword="null"/> to keep
	/// the server's positions.
	/// </param>
	/// <returns>
	/// The resolved definition location, or <see langword="null"/> when the response does not contain a usable document
	/// URI or the target carries no usable range.
	/// </returns>
	/// <remarks>
	/// A response that offers several targets resolves to its first usable target: the shared definition model
	/// carries a single location, so any further targets are not represented. A target in a document that is no file
	/// keeps its URI, whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>. A target whose URI
	/// no document can have, such as a <c>file</c> URI that names another machine under the default authority policy,
	/// or whose range cannot be converted, is skipped rather than ending the search, so an unusable target ahead
	/// of a valid one does not suppress the valid result.
	/// </remarks>
	internal static DefinitionLocation? Parse(
		DefinitionResponse? response,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		ServerLineMapCache? positions = null
	)
	{
		if (response is null)
			return null;

		IReadOnlyList<DefinitionTargetPayload> targets = response.Targets;

		for (int i = 0; i < targets.Count; i++)
		{
			if (ToLocation(targets[i], authority, positions) is { } location)
				return location;
		}

		return null;
	}

	/// <summary>Parses every usable location from an LSP definition response.</summary>
	/// <param name="response">The definition response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="authority">What a location URI with a remote authority becomes.</param>
	/// <param name="positions">
	/// Converts the ranges of the targets to the host's line numbering, or <see langword="null"/> to keep
	/// the server's positions.
	/// </param>
	/// <returns>
	/// The usable locations in the order the server sent them, which is empty for a missing response.
	/// </returns>
	/// <remarks>
	/// A target that <see cref="Parse"/> skips is left out, and the others stay.
	/// </remarks>
	internal static IReadOnlyList<DefinitionLocation> ParseAll(
		DefinitionResponse? response,
		FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly,
		ServerLineMapCache? positions = null
	)
	{
		if (response is null)
			return [];

		return [.. response.Targets.Select(target => ToLocation(target, authority, positions)).OfType<DefinitionLocation>()];
	}

	private static DefinitionLocation? ToLocation(DefinitionTargetPayload target, FileUriAuthorityPolicy authority, ServerLineMapCache? positions)
	{
		if (
			!DocumentUri.TryParse(target.Uri, authority, out DocumentUri? documentUri)
			|| !ProtocolRangeConversion.TryGetTextPositionRange(target.TargetRange, out TextPositionRange targetRange)
		)
		{
			return null;
		}

		TextPositionRange? selectionRange = ProtocolRangeConversion.TryGetTextPositionRange(target.TargetSelectionRange, out TextPositionRange selection)
			? selection
			: null;

		if (positions is not null)
		{
			targetRange = positions.ToHost(documentUri, targetRange);
			selectionRange = selectionRange is { } serverSelection ? positions.ToHost(documentUri, serverSelection) : null;
		}

		return new DefinitionLocation(targetRange, documentUri, selectionRange);
	}
}
