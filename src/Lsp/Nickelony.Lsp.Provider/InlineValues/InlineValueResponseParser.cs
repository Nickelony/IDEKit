using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class InlineValueResponseParser
{
	/// <summary>Parses the values of a <c>textDocument/inlineValue</c> response into the shared model.</summary>
	/// <param name="response">The values the server answered.</param>
	/// <param name="document">The document the request addressed.</param>
	/// <param name="documentText">
	/// The text of the document, which names a lookup or an expression that leaves out its own text.
	/// </param>
	/// <remarks>
	/// An entry without a usable range, or whose text, variable name or expression is empty, is dropped individually.
	/// A lookup that names no variable looks up the text of its range, and an expression that names none evaluates it.
	/// </remarks>
	internal static IReadOnlyList<InlineValue> Parse(IReadOnlyList<InlineValuePayload>? response, RequestedDocument document, string documentText)
	{
		if (response is null || response.Count == 0)
			return [];

		var values = new List<InlineValue>(response.Count);

		foreach (InlineValuePayload payload in response)
		{
			if (
				payload.Range is not { } payloadRange
				|| !ProtocolRangeConversion.TryGetOffsetRange(payloadRange, document.LineMap, out TextRange range)
			)
			{
				continue;
			}

			if (payload.Text is not null)
			{
				if (payload.Text.Length > 0)
					values.Add(new InlineValue(range, InlineValueKind.Text, payload.Text));
			}
			else if (payload.CaseSensitiveLookup is { } isCaseSensitive)
			{
				string name = payload.VariableName ?? Slice(documentText, range);

				if (name.Length > 0)
					values.Add(new InlineValue(range, InlineValueKind.VariableLookup, name) { IsCaseSensitive = isCaseSensitive });
			}
			else
			{
				string expression = payload.Expression ?? Slice(documentText, range);

				if (expression.Length > 0)
					values.Add(new InlineValue(range, InlineValueKind.EvaluatableExpression, expression));
			}
		}

		return values;
	}

	private static string Slice(string text, TextRange range)
	{
		int start = Math.Min(range.Offset, text.Length);
		int end = Math.Min(range.EndOffset, text.Length);

		return text[start..end];
	}
}
