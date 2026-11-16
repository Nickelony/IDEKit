using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The payload a listed hierarchy item carries in <c>Data</c>, which the expansion requests send back to the server.
/// </summary>
/// <param name="Payload">The item as the server listed it, with its opaque <c>data</c>.</param>
/// <param name="Owner">
/// The provider that listed the item, which is the only one whose server minted the <c>data</c>.
/// </param>
/// <param name="ConnectionGeneration">
/// The connection generation that was active when the provider received the answer, whose server minted
/// the <c>data</c>.
/// </param>
internal sealed record HierarchyOffer(HierarchyItemPayload Payload, object Owner, long ConnectionGeneration);
