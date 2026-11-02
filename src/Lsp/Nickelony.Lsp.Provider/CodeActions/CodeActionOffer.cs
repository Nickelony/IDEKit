using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers what the provider needs to resolve a code action it offered: the action as the server sent it, the document it was offered for, and
/// the connection that offered it.
/// </summary>
/// <param name="Payload">The action exactly as the server sent it, which <c>codeAction/resolve</c> takes back unchanged.</param>
/// <param name="DocumentId">The identifier of the document the action was offered for, as the code-action request named it.</param>
/// <param name="DocumentText">The text of that document at the request, which the action's positions and the server's state refer to.</param>
/// <param name="ConnectionGeneration">The connection generation that answered the request, whose server minted the <c>data</c> of the action.</param>
/// <remarks>
/// The offer travels as the opaque <see cref="Nickelony.CodeKit.LanguageFeatures.CodeActions.CodeAction.Data"/> of the action, so a host hands
/// it back without reading it. The resolution compares <paramref name="DocumentText"/> with the text the provider tracks, because a server resolves
/// an action against the text it holds and not against the text the host showed the user. It compares <paramref name="ConnectionGeneration"/> with
/// the active one, because a restarted server never minted the <c>data</c>.
/// </remarks>
internal sealed record CodeActionOffer(CodeActionPayload Payload, string DocumentId, string DocumentText, long ConnectionGeneration);
