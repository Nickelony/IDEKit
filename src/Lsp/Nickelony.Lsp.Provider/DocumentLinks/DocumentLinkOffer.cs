using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The payload a listed link carries in <c>Data</c>, which <c>documentLink/resolve</c> sends back to the server.
/// </summary>
/// <param name="Payload">The link as the server listed it, with its opaque <c>data</c>.</param>
/// <param name="Owner">
/// The provider that listed the link, which is the only one whose server minted the <c>data</c>.
/// </param>
/// <param name="ConnectionGeneration">
/// The connection generation that was active when the provider received the answer, whose server minted
/// the <c>data</c>.
/// </param>
internal sealed record DocumentLinkOffer(DocumentLinkPayload Payload, object Owner, long ConnectionGeneration);
