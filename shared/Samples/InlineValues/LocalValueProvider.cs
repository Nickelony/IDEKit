using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Lists the value of each local variable that the script initializes with a literal, on the lines
/// up to the one where the sample stopped.
/// </summary>
/// <remarks>
/// <para>
/// A <c>local name = literal</c> statement is listed as a text value that holds the whole <c>name = literal</c>,
/// and each later use of the name on a line is listed once as a variable lookup, which <see cref="Evaluate"/> answers
/// from the literal. The sample has no debugger, so the value of a variable is the literal
/// it was declared with, and a variable that the script assigns again shows that first value.
/// </para>
/// <para>
/// A name after a dot is a member, and a name in a comment or a string is no use, so neither is listed.
/// The language-server provider of the sample answers the same request from the Lua server, which holds no debugger
/// either and answers no inline values.
/// </para>
/// </remarks>
internal sealed partial class LocalValueProvider : IInlineValueProvider
{
	public Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;
		string code = DeclarationScanner.StripCommentsAndStrings(text);

		IReadOnlyList<LocalLiteral> locals = FindLocals(text, code);

		// The stopped line shows its values too, so the limit is the end of the line that holds the stopped location.
		int lineEnd = text.IndexOf('\n', request.Context.StoppedLocation.EndOffset);
		int limit = lineEnd < 0 ? text.Length : lineEnd;

		bool IsShown(int offset) => offset >= request.Range.Offset && offset <= request.Range.EndOffset && offset <= limit;

		List<InlineValue> values = [];

		foreach (LocalLiteral local in locals.Where(local => IsShown(local.NameRange.Offset)))
			values.Add(new InlineValue(local.NameRange, InlineValueKind.Text, $"{local.Name} = {local.Literal}"));

		HashSet<(string Name, int LineStart)> listed = [];

		foreach (Match use in NamePattern().Matches(code).Where(match => IsShown(match.Index)))
		{
			LocalLiteral? local = locals.FirstOrDefault(candidate => string.Equals(candidate.Name, use.Value, StringComparison.Ordinal));

			bool isUse = local is not null && use.Index > local.NameRange.Offset && !IsMember(code, use.Index);

			// One value per variable and line is enough, and a second use on the line would only repeat it.
			if (isUse && listed.Add((use.Value, text.LastIndexOf('\n', use.Index) + 1)))
			{
				values.Add(
					new InlineValue(new TextRange(use.Index, use.Length), InlineValueKind.VariableLookup, use.Value) { IsCaseSensitive = true }
				);
			}
		}

		return Task.FromResult<IReadOnlyList<InlineValue>?>([.. values.OrderBy(value => value.Range.Offset)]);
	}

	/// <summary>
	/// Returns the literal that the script declares a local variable with, which stands for the value the sample
	/// debugger holds.
	/// </summary>
	/// <param name="text">The text of the script.</param>
	/// <param name="name">The name of the variable.</param>
	/// <returns>
	/// The literal as the script writes it, or <see langword="null"/> when no local statement initializes the name
	/// with a literal.
	/// </returns>
	internal static string? Evaluate(string text, string name)
	{
		List<LocalLiteral> locals = FindLocals(text, DeclarationScanner.StripCommentsAndStrings(text));
		return locals.Find(local => string.Equals(local.Name, name, StringComparison.Ordinal))?.Literal;
	}

	[GeneratedRegex(@"\blocal\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=(?!=)", RegexOptions.CultureInvariant)]
	private static partial Regex LocalPattern();

	[GeneratedRegex(
		@"\G\s*(?<literal>-?\d+(?:\.\d+)?|true|false|nil|""(?:[^""\\\n]|\\.)*""|'(?:[^'\\\n]|\\.)*')[ \t]*(?:--[^\n]*)?(?=\r?$)",
		RegexOptions.CultureInvariant | RegexOptions.Multiline
	)]
	private static partial Regex LiteralPattern();

	[GeneratedRegex("[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant)]
	private static partial Regex NamePattern();

	// The first statement of a name decides its value, and the literal is read from the text because the stripped code has blanked the strings.
	private static List<LocalLiteral> FindLocals(string text, string code)
	{
		List<LocalLiteral> locals = [];

		foreach (Match local in LocalPattern().Matches(code))
		{
			Group name = local.Groups["name"];
			Match literal = LiteralPattern().Match(text, local.Index + local.Length);

			if (literal.Success && locals.TrueForAll(known => !string.Equals(known.Name, name.Value, StringComparison.Ordinal)))
				locals.Add(new LocalLiteral(name.Value, new TextRange(name.Index, name.Length), literal.Groups["literal"].Value));
		}

		return locals;
	}

	private static bool IsMember(string code, int nameIndex)
	{
		int before = nameIndex - 1;

		while (before >= 0 && char.IsWhiteSpace(code[before]))
			before--;

		return before >= 0 && code[before] is '.' or ':';
	}

	private sealed record LocalLiteral(string Name, TextRange NameRange, string Literal);
}
