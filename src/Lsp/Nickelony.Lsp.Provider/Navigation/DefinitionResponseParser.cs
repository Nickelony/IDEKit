using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class DefinitionResponseParser
{
	/// <summary>Parses a definition location from an LSP definition response.</summary>
	/// <param name="response">The definition response payload, or <see langword="null"/> when unavailable.</param>
	/// <param name="authority">What a target URI with a remote authority becomes.</param>
	/// <returns>
	/// The resolved definition location, or <see langword="null"/> when the response does not contain a usable local file URI or the target carries
	/// no usable range.
	/// </returns>
	/// <remarks>
	/// A response that offers several targets resolves to its first usable target: the shared definition model carries a single location,
	/// so any further targets are not represented. A target that does not resolve to a local path or whose range cannot be converted is skipped
	/// rather than ending the search, so a non-local library target ahead of a valid local one does not suppress the local result.
	/// </remarks>
	internal static DefinitionLocation? Parse(DefinitionResponse? response, FileUriAuthorityPolicy authority = FileUriAuthorityPolicy.AllowRemote)
	{
		if (response is null)
			return null;

		IReadOnlyList<DefinitionTargetPayload> targets = response.Targets;

		for (int i = 0; i < targets.Count; i++)
		{
			DefinitionTargetPayload target = targets[i];

			if (
				!DocumentUriConversion.TryGetLocalPath(target.Uri, authority, out string filePath)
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

			return new(targetRange, filePath, selectionRange);
		}

		return null;
	}
}
