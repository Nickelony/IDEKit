using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class DefinitionResponseParser
{
	/// <summary>Parses a definition location from an LSP definition response.</summary>
	/// <returns>
	/// The resolved definition location, or <see langword="null"/> when the response does not contain a usable document URI or the target carries
	/// no usable range.
	/// </returns>
	/// <remarks>
	/// A response that offers several targets resolves to its first usable target: the shared definition
	/// model carries a single location, so any further targets are not represented. A target in a document that is no file keeps its URI,
	/// whose <see cref="DocumentUri.LocalPath"/> is <see langword="null"/>. A target whose URI no document can have, such as a <c>file</c> URI
	/// that names another machine under the default authority policy, or whose range cannot be converted, is skipped rather than ending the search,
	/// so an unusable target ahead of a valid one does not suppress the valid result.
	/// </remarks>
	internal static DefinitionLocation? Parse(DefinitionResponse? response, FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.LocalOnly)
	{
		if (response is null)
			return null;

		IReadOnlyList<DefinitionTargetPayload> targets = response.Targets;

		for (int i = 0; i < targets.Count; i++)
		{
			DefinitionTargetPayload target = targets[i];

			if (
				!DocumentUri.TryParse(target.Uri, authority, out DocumentUri? documentUri)
				|| !ProtocolRangeConversion.TryGetTextPositionRange(target.TargetRange, out TextPositionRange targetRange)
			)
			{
				continue;
			}

			TextPositionRange? selectionRange = ProtocolRangeConversion.TryGetTextPositionRange(
				target.SelectionRange,
				out TextPositionRange selection
			)
				? selection
				: null;

			return new(targetRange, documentUri, selectionRange);
		}

		return null;
	}
}
