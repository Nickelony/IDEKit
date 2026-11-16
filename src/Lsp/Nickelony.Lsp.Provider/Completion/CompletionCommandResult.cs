namespace Nickelony.Lsp.Provider;

/// <summary>
/// What the command of a completion item comes to: a command that the server executes, or the edit the profile builds
/// from it.
/// </summary>
/// <param name="Edit">The client edit, or <see langword="null"/> when the profile built none.</param>
/// <param name="Command">
/// The command that the server executes, or <see langword="null"/> when the server executes none.
/// </param>
internal readonly record struct CompletionCommandResult(CompletionClientEdit? Edit, CodeActionCommand? Command);
