using System.Text.Json;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The command of a completion item that only the client can run, which a profile turns into the edit it names.
/// </summary>
/// <param name="Name">
/// The identifier of the command, which the server's <c>executeCommandProvider</c> does not list.
/// </param>
/// <param name="Arguments">
/// The arguments of the command in the order the server sent them, which are empty when it sent none.
/// </param>
public sealed record ClientCompletionCommand(string Name, IReadOnlyList<JsonElement> Arguments);
