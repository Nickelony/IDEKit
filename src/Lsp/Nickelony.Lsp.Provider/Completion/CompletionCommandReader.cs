using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Reads the command of a completion item: as a command that the server executes, or as the edit a profile turns
/// it into.
/// </summary>
/// <param name="context">
/// The client, whose negotiated capabilities name the commands that the server executes, and the logger.
/// </param>
/// <param name="clientEditFactory">
/// Turns a command that only the client can run into an edit, or is <see langword="null"/> when the profile has none.
/// </param>
/// <remarks>
/// A command that the server lists in its <c>executeCommandProvider</c>
/// becomes the <see cref="CompletionItem.Command"/> of the item, which the provider
/// runs through <c>workspace/executeCommand</c> after the commit. Any other command goes to the profile, and the item
/// commits the edit that the profile builds; without one, the command is dropped, because nothing can run it.
/// </remarks>
internal sealed class CompletionCommandReader(ProviderContext context, Func<ClientCompletionCommand, ClientCompletionEdit?>? clientEditFactory)
{
	/// <summary>Reads the command of a payload.</summary>
	/// <param name="payload">The item as the server sent it.</param>
	/// <param name="lineMap">The line map of the text that the request was made for.</param>
	/// <returns>
	/// The command that the server executes, the client edit that the profile builds, or neither when the payload
	/// has no command or nothing can run it; never both.
	/// </returns>
	internal CompletionCommandResult Read(Protocol.CompletionItemPayload payload, TextLineMap lineMap)
	{
		if (payload.Command is not { Command: { } name } command || string.IsNullOrWhiteSpace(name))
			return default;

		if (IsExecutedByServer(name))
		{
			return new CompletionCommandResult(
				Edit: null,

				Command: new CodeActionCommand(
					string.IsNullOrWhiteSpace(command.Title) ? payload.Label ?? name : command.Title,
					name,
					command.Arguments is { } arguments ? [.. arguments.Select(static argument => (object?)argument)] : null
				)
			);
		}

		CompletionClientEdit? edit = ReadClientEdit(payload, lineMap);

		if (edit is null)
		{
			context.Logger.LogDebug(
				"Ignoring the command '{Command}' of the {DisplayName} completion item '{Label}' because nothing can run it.",
				context.CutServerText(name),
				context.ProviderDisplayName,
				context.CutServerText(payload.Label)
			);
		}

		return new CompletionCommandResult(edit, Command: null);
	}

	/// <summary>Reads the client edit of a payload.</summary>
	/// <param name="payload">The item as the server sent it.</param>
	/// <param name="lineMap">The line map of the text that the request was made for.</param>
	/// <returns>
	/// The edit, or <see langword="null"/> when the payload has no command that the profile turns into an edit.
	/// </returns>
	internal CompletionClientEdit? ReadClientEdit(Protocol.CompletionItemPayload payload, TextLineMap lineMap)
	{
		if (clientEditFactory is null || payload.Command is not { Command: { } name } command || IsExecutedByServer(name))
			return null;

		ClientCompletionEdit? edit;

		try
		{
			edit = clientEditFactory(new ClientCompletionCommand(name, command.Arguments ?? []));
		}
		catch (Exception exception)
		{
			context.Logger.LogWarning(
				exception,
				"Ignoring the command '{Command}' of the {DisplayName} completion item '{Label}' because its profile could not build the edit.",
				context.CutServerText(name),
				context.ProviderDisplayName,
				context.CutServerText(payload.Label)
			);

			return null;
		}

		if (edit is null || !TryGetOffsetRange(edit.Range, lineMap, out TextRange range))
			return null;

		// The server counts the caret from the start of the document, and the edit counts it from the start of its text.
		int? caretOffset = edit.IsSnippet || edit.ResultingCaretOffset is not { } resulting ? null : resulting - range.Offset;

		if (caretOffset is { } offset && (offset < 0 || offset > edit.NewText.Length))
			caretOffset = null;

		return new CompletionClientEdit(
			new CompletionTextEdit(range, newText: edit.NewText) { CaretOffsetInNewText = caretOffset },
			edit.IsSnippet ? CompletionInsertTextFormat.Snippet : CompletionInsertTextFormat.PlainText
		);
	}

	// A range outside the document is dropped instead of clamped, as the range of a listed edit is, because it addresses text that is not there.
	private static bool TryGetOffsetRange(TextPositionRange range, TextLineMap lineMap, out TextRange offsets)
	{
		offsets = default;

		return range.Start.Line >= 0
			&& range.Start.Character >= 0
			&& range.End.Character >= 0
			&& range.End.Line < lineMap.LineCount
			&& lineMap.TryGetOffsetRange(range, out offsets);
	}

	private bool IsExecutedByServer(string name) =>
		context.Client is { } client && client.NegotiatedCapabilities.ExecuteCommandNames.Contains(name, StringComparer.Ordinal);
}
