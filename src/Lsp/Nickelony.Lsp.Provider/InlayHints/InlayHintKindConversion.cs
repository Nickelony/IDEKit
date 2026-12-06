using Nickelony.CodeKit.LanguageFeatures.InlayHints;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the protocol inlay hint kind onto the shared <see cref="InlayHintKind"/> vocabulary.</summary>
/// <remarks>
/// It lives with the protocol boundary because the mapping pins protocol members, while the shared vocabulary
/// itself stays protocol-free and numbers its members from zero.
/// </remarks>
internal static class InlayHintKindConversion
{
	/// <summary>Resolves a protocol inlay hint kind to the corresponding shared kind.</summary>
	/// <param name="kind">The protocol inlay hint kind, or <see langword="null"/> when the server named none.</param>
	/// <returns>
	/// The matching kind, or <see cref="InlayHintKind.Other"/> for an omitted or unrecognized kind.
	/// </returns>
	internal static InlayHintKind FromProtocol(Protocol.InlayHintKind? kind)
	{
		return kind switch
		{
			Protocol.InlayHintKind.Type => InlayHintKind.Type,
			Protocol.InlayHintKind.Parameter => InlayHintKind.Parameter,
			_ => InlayHintKind.Other,
		};
	}
}
