using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers what the provider needs to resolve a code action it offered:
/// the action as the server sent it, the document it was offered for, and the connection that offered it.
/// </summary>
/// <param name="Payload">
/// The action as the server sent it, or the title and kind of an action that a profile built from a client command.
/// </param>
/// <param name="DocumentUri">The document the action was offered for.</param>
/// <param name="DocumentText">The text of that document at the time.</param>
/// <param name="ConnectionGeneration">The connection that offered the action.</param>
/// <param name="Resolution">
/// The request that resolves an action a profile built from a client command,
/// or <see langword="null"/> for <c>codeAction/resolve</c> with the payload.
/// </param>
/// <remarks>
/// The offer travels as the opaque <see cref="Nickelony.CodeKit.LanguageFeatures.CodeActions.CodeAction.Data"/>
/// of the action, so a host hands it back without reading it, and <c>codeAction/resolve</c> takes
/// the payload back unchanged. The resolution compares <paramref name="DocumentText"/> with the text
/// the provider tracks, because a server resolves an action against the text it holds and not against the text the host
/// showed the user. It compares <paramref name="ConnectionGeneration"/> with the active one, because a restarted server
/// never minted the <c>data</c>.
/// </remarks>
internal sealed record CodeActionOffer(
	CodeActionPayload Payload,
	DocumentUri DocumentUri,
	string DocumentText,
	long ConnectionGeneration,
	CodeActionResolveDescriptor? Resolution = null
);

/// <summary>The request that resolves an action that a profile built from a client command.</summary>
/// <param name="Method">The LSP method to send.</param>
/// <param name="Parameters">The parameters to send it with.</param>
internal sealed record CodeActionResolveDescriptor(string Method, JsonElement Parameters);
