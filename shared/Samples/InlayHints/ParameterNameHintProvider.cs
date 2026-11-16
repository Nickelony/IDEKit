using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Hints the name of the parameter in front of each argument of a call to a function that the document declares.
/// </summary>
/// <remarks>
/// <para>
/// The provider reads the declarations of the document with <see cref="DeclarationScanner"/> and the calls
/// with a pattern, so it knows no function of a library and no method. An argument that is the name of its parameter,
/// an argument beyond the parameters and a call inside a comment or a string get no hint.
/// </para>
/// <para>
/// The language-server provider of the sample answers the same request from the Lua server, which names the parameters
/// of a library function too.
/// </para>
/// </remarks>
internal sealed partial class ParameterNameHintProvider : IInlayHintProvider
{
	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;

		// The comments and strings are blanked to spaces, so a parenthesis or a comma inside one never splits an argument.
		string code = DeclarationScanner.StripCommentsAndStrings(text);

		Dictionary<string, IReadOnlyList<string>> functions = [];

		foreach (FunctionDeclaration function in DeclarationScanner.FindFunctions(text))
			functions[function.Name] = [.. function.Parameters.Select(parameter => parameter.Name)];

		List<InlayHint> hints = [];

		foreach (Match call in CallPattern().Matches(code))
		{
			Group callee = call.Groups["name"];

			if (!functions.TryGetValue(callee.Value, out IReadOnlyList<string>? parameters) || IsDeclaration(code, callee.Index))
				continue;

			AddArgumentHints(text, code, openParenthesis: call.Index + call.Length - 1, parameters, range: request.Range, hints);
		}

		return Task.FromResult<IReadOnlyList<InlayHint>?>(hints);
	}

	[GeneratedRegex(@"(?<![A-Za-z0-9_.])(?<name>[A-Za-z_][A-Za-z0-9_.]*)\s*\(", RegexOptions.CultureInvariant)]
	private static partial Regex CallPattern();

	[GeneratedRegex(@"\bfunction\s+$", RegexOptions.CultureInvariant)]
	private static partial Regex DeclarationKeyword();

	private static bool IsDeclaration(string code, int calleeIndex) => DeclarationKeyword().IsMatch(code.AsSpan(0, calleeIndex));

	private static void AddArgumentHints(
		string text,
		string code,
		int openParenthesis,
		IReadOnlyList<string> parameters,
		TextRange range,
		List<InlayHint> hints
	)
	{
		int depth = 0;
		int argumentStart = openParenthesis + 1;
		int argument = 0;

		for (int index = openParenthesis; index < code.Length && argument < parameters.Count; index++)
		{
			char character = code[index];

			if (character is '(' or '{' or '[')
			{
				depth++;
			}
			else if (character is ')' or '}' or ']')
			{
				depth--;

				if (depth == 0)
				{
					AddHint(text, start: argumentStart, end: index, parameter: parameters[argument], range, hints);
					return;
				}
			}
			else if (character == ',' && depth == 1)
			{
				AddHint(text, start: argumentStart, end: index, parameter: parameters[argument], range, hints);

				argument++;
				argumentStart = index + 1;
			}
		}
	}

	private static void AddHint(string text, int start, int end, string parameter, TextRange range, List<InlayHint> hints)
	{
		int offset = start;

		while (offset < end && char.IsWhiteSpace(text[offset]))
			offset++;

		// An empty argument has no text to stand in front of, and an argument that already says the name needs no hint.
		if (offset == end || text.AsSpan(offset, end - offset).TrimEnd().SequenceEqual(parameter.AsSpan()))
			return;

		if (offset >= range.Offset && offset <= range.EndOffset)
			hints.Add(new InlayHint(offset, $"{parameter}:", InlayHintKind.Parameter) { PaddingRight = true });
	}
}
