using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers what the provider needs to resolve a code action it offered:
/// the action as the server sent it, the document it was offered for, and the connection that offered it.
/// </summary>
/// <remarks>
/// The offer travels as the opaque <see cref="Nickelony.CodeKit.LanguageFeatures.CodeActions.CodeAction.Data"/>
/// of the action, so a host hands it back without reading it, and <c>codeAction/resolve</c> takes the payload back unchanged. The resolution compares
/// <paramref name="DocumentText"/> with the text the provider tracks, because a server resolves an action against the text it holds
/// and not against the text the host showed the user. It compares <paramref name="ConnectionGeneration"/> with the active one, because a restarted
/// server never minted the <c>data</c>.
/// </remarks>
internal sealed record CodeActionOffer(CodeActionPayload Payload, DocumentUri DocumentUri, string DocumentText, long ConnectionGeneration);
