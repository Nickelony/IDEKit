using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the protocol highlight kind onto the shared <see cref="DocumentHighlightKind"/> vocabulary.</summary>
/// <remarks>
/// It lives with the protocol boundary because the mapping pins protocol members, while the shared vocabulary
/// itself stays protocol-free and numbers its members from zero.
/// </remarks>
internal static class DocumentHighlightKindConversion
{
	/// <summary>Resolves a protocol highlight kind to the corresponding shared kind.</summary>
	/// <param name="kind">The protocol highlight kind, or <see langword="null"/> when the server named none.</param>
	/// <returns>
	/// The matching kind, or <see cref="DocumentHighlightKind.Text"/> for an omitted or unrecognized kind.
	/// </returns>
	internal static DocumentHighlightKind FromProtocol(Protocol.DocumentHighlightKind? kind)
	{
		return kind switch
		{
			Protocol.DocumentHighlightKind.Read => DocumentHighlightKind.Read,
			Protocol.DocumentHighlightKind.Write => DocumentHighlightKind.Write,
			_ => DocumentHighlightKind.Text,
		};
	}
}
