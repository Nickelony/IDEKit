using System.Text.Json;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// A code action of a server whose command only the client can run, which a profile turns into the actions it offers.
/// </summary>
/// <param name="Title">The title of the action, which is never blank.</param>
/// <param name="Kind">
/// The kind of the action, such as <c>quickfix</c>, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="Name">
/// The identifier of the command, which the server's <c>executeCommandProvider</c> does not list.
/// </param>
/// <param name="Arguments">
/// The arguments of the command in the order the server sent them, which are empty when it sent none.
/// </param>
public sealed record ClientCodeActionCommand(string Title, string? Kind, string Name, IReadOnlyList<JsonElement> Arguments);
