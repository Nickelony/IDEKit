using System.Text.Json;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Builds the edit that the client commits for a completion item whose command the Roslyn language server leaves to it.
/// </summary>
/// <remarks>
/// <para>
/// The server lists a completion whose change is more than the word typed, such as the body
/// of an override or the <c>async</c> that an <c>await</c> needs in its method, with an edit of the typed
/// word and no more. The resolved item carries the change as the command <c>roslyn.client.completionComplexEdit</c>,
/// which is not in the server's <c>executeCommandProvider</c>, because the client applies it.
/// </para>
/// <para>
/// The arguments of the command are the document, the edit, whether the text of the edit is a snippet, and the offset
/// of the caret in the document the edit produces, which is <c>-1</c> when the caret is to stay after the text.
/// The range of the edit may start before the word typed, as it does for an override, which replaces the keyword too.
/// </para>
/// </remarks>
internal static class ClientCompletionEditBuilder
{
	internal const string ComplexEditCommand = "roslyn.client.completionComplexEdit";

	private const int EditArgument = 1;
	private const int IsSnippetArgument = 2;
	private const int CaretArgument = 3;

	/// <summary>Builds the edit of a command.</summary>
	/// <param name="command">The command of a completion item.</param>
	/// <returns>
	/// The edit, or <see langword="null"/> when the command is not the complex edit or its arguments
	/// are not what the server sends.
	/// </returns>
	internal static ClientCompletionEdit? Build(ClientCompletionCommand command)
	{
		if (!string.Equals(command.Name, ComplexEditCommand, StringComparison.Ordinal) || command.Arguments.Count <= EditArgument)
			return null;

		JsonElement edit = command.Arguments[EditArgument];

		if (edit.ValueKind != JsonValueKind.Object || ReadRange(edit) is not { } range || ReadString(edit, "newText") is not { } newText)
			return null;

		bool isSnippet = command.Arguments.Count > IsSnippetArgument && command.Arguments[IsSnippetArgument].ValueKind == JsonValueKind.True;

		int? caret =
			command.Arguments.Count > CaretArgument
			&& command.Arguments[CaretArgument] is { ValueKind: JsonValueKind.Number } number
			&& number.TryGetInt32(out int offset)
			&& offset >= 0
				? offset
				: null;

		return new ClientCompletionEdit
		{
			Range = range,
			NewText = newText,
			IsSnippet = isSnippet,
			ResultingCaretOffset = caret,
		};
	}

	private static TextPositionRange? ReadRange(JsonElement edit)
	{
		if (!edit.TryGetProperty("range", out JsonElement range) || range.ValueKind != JsonValueKind.Object)
			return null;

		return ReadPosition(range, "start") is { } start && ReadPosition(range, "end") is { } end ? new TextPositionRange(start, end) : null;
	}

	private static TextPosition? ReadPosition(JsonElement range, string name)
	{
		if (!range.TryGetProperty(name, out JsonElement position) || position.ValueKind != JsonValueKind.Object)
			return null;

		return ReadInt(position, "line") is { } line && ReadInt(position, "character") is { } character ? new TextPosition(line, character) : null;
	}

	private static int? ReadInt(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
			? number
			: null;
	}

	private static string? ReadString(JsonElement element, string name) =>
		element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
