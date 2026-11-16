using System.Text.Json;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>Parses the answer of the Roslyn language server to <c>textDocument/_vs_onAutoInsert</c>.</summary>
/// <remarks>
/// The answer holds the edit as <c>_vs_textEdit</c> and its format as <c>_vs_textEditFormat</c>, where <c>2</c> says
/// the text is a snippet. An answer without an edit, such as the JSON <c>null</c> of a character the server
/// writes nothing for, reads as no edit.
/// </remarks>
internal static class AutoInsertAnswerParser
{
	private const int SnippetFormat = 2;

	/// <summary>Parses the edit of an answer.</summary>
	/// <param name="answer">The raw result of the request.</param>
	/// <returns>The edit, or <see langword="null"/> when the answer holds none or holds one of another shape.</returns>
	internal static AutoInsertEdit? Parse(JsonElement answer)
	{
		if (
			answer.ValueKind != JsonValueKind.Object
			|| !answer.TryGetProperty("_vs_textEdit", out JsonElement edit)
			|| edit.ValueKind != JsonValueKind.Object
			|| ReadRange(edit) is not { } range
			|| !edit.TryGetProperty("newText", out JsonElement newText)
			|| newText.ValueKind != JsonValueKind.String
		)
		{
			return null;
		}

		bool isSnippet =
			answer.TryGetProperty("_vs_textEditFormat", out JsonElement format)
			&& format.ValueKind == JsonValueKind.Number
			&& format.TryGetInt32(out int kind)
			&& kind == SnippetFormat;

		return new AutoInsertEdit(range, newText.GetString() ?? string.Empty, isSnippet);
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
}
