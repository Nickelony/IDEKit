using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Suggests the statement templates of Lua that start with the word before the caret, such as a loop or a function.
/// </summary>
/// <remarks>
/// <para>
/// The provider suggests only at the end of a line, because a template is a whole statement and the faded text
/// would otherwise sit in front of code. Typing the first letters of several templates offers all of them, which Alt+]
/// and Alt+[ step through.
/// </para>
/// <para>
/// The Lua server of the sample advertises no inline completion, so with the server running no suggestion appears.
/// </para>
/// </remarks>
internal sealed class TemplateInlineCompletionProvider : IInlineCompletionProvider
{
	private static readonly string[] s_templates =
	[
		"for i = 1, 10 do end",
		"for key, value in pairs(table) do end",
		"function name(parameters) end",
		"local function name(parameters) end",
		"if condition then end",
		"while condition do end",
		"return nil",
		"print(\"\")",
	];

	public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		string text = request.DocumentText;
		int caret = request.CaretOffset;

		// The rest of the line must be blank: a template is a whole statement.
		int lineEnd = caret;

		while (lineEnd < text.Length && text[lineEnd] is not ('\r' or '\n'))
			lineEnd++;

		if (!string.IsNullOrWhiteSpace(text[caret..lineEnd]))
			return Task.FromResult<IReadOnlyList<InlineCompletionItem>?>([]);

		int wordStart = caret;

		while (wordStart > 0 && (char.IsLetterOrDigit(text[wordStart - 1]) || text[wordStart - 1] == '_'))
			wordStart--;

		string word = text[wordStart..caret];

		// A pause in the middle of nothing asks for no suggestion, but an explicit request offers every template.
		if (word.Length == 0 && request.TriggerKind != InlineCompletionTriggerKind.Invoked)
			return Task.FromResult<IReadOnlyList<InlineCompletionItem>?>([]);

		var range = TextRange.FromBounds(wordStart, lineEnd);

		IReadOnlyList<InlineCompletionItem> items =
		[
			.. s_templates
				.Where(template => template.Length > word.Length && template.StartsWith(word, StringComparison.Ordinal))
				.Select(template => new InlineCompletionItem(template, range)),
		];

		return Task.FromResult<IReadOnlyList<InlineCompletionItem>?>(items);
	}
}
