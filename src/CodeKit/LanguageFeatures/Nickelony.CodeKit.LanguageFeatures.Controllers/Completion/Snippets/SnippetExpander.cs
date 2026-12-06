using System.Text;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>
/// Expands LSP snippet syntax into visible text and a tabstop model that hosts can use for snippet sessions.
/// </summary>
/// <remarks>
/// The expander understands the subset of the LSP snippet grammar that completion providers actually emit;
/// a construct outside that subset keeps its literal text and no input is ever dropped or truncated.
/// Any escape character other than the supported ones keeps its backslash, because the expander is a tolerant consumer
/// of real-world snippet text rather than a validating parser. Expansion never throws for text input.
/// </remarks>
public sealed class SnippetExpander : ISnippetExpander
{
	/// <summary>
	/// The maximum nesting depth of default-text placeholders the expander resolves; a deeper one stays literal.
	/// </summary>
	private const int MaxNestingDepth = 32;

	private readonly Func<string, string?>? _getVariableValue;

	private SnippetExpander(Func<string, string?>? getVariableValue) => _getVariableValue = getVariableValue;

	/// <summary>
	/// The expander of the LSP snippet dialect, which the commit path uses unless a host supplies another.
	/// </summary>
	/// <remarks>
	/// It resolves no variable, so <see cref="WithVariables"/> creates the expander of a host that does.
	/// </remarks>
	public static SnippetExpander Default { get; } = new(getVariableValue: null);

	/// <summary>
	/// Creates an expander that resolves the variables of a snippet through <paramref name="getVariableValue"/>.
	/// </summary>
	/// <param name="getVariableValue">
	/// Returns the value of a variable by name, or <see langword="null"/> for a variable the host does not know.
	/// </param>
	/// <returns>
	/// An expander that expands as <see cref="Default"/> does and also resolves variables, so a host passes it to
	/// <see cref="Commit.CompletionInsertionResolver"/>, or passes its <see cref="Expand"/> method as the
	/// <c>ExpandSnippet</c> hook of the binding's <c>CompletionItemAdapterHooks</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="getVariableValue"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A variable is <c>$NAME</c>, <c>${NAME}</c>,
	/// <c>${NAME:default}</c> or <c>${NAME/regex/format/options}</c>. A name is ASCII letters,
	/// digits and underscores that do not start with a digit. A value that is <see langword="null"/>
	/// or empty takes the default text, which may hold placeholders. A variable the host does not know
	/// and that has no default keeps its literal text. The transform rewrites the value; the format reads the match
	/// groups as <c>$1</c>, <c>${1:/upcase}</c>, <c>${1:+text}</c>, <c>${1:-text}</c> and <c>${1:?text:other}</c>.
	/// A transform that does not apply, such as one on a tabstop, on an unknown variable, or with a regular expression
	/// that does not compile, keeps its source text as written, and its format creates no tabstop.
	/// </remarks>
	public static SnippetExpander WithVariables(Func<string, string?> getVariableValue)
	{
		ArgumentNullException.ThrowIfNull(getVariableValue);
		return new(getVariableValue);
	}

	/// <summary>Expands <paramref name="snippet"/> into its visible text and placeholder model.</summary>
	/// <param name="snippet">The snippet text to expand.</param>
	/// <returns>
	/// The expanded text together with the placeholders; plain text without <c>$</c> or <c>\</c> is returned unchanged
	/// with no placeholders.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="snippet"/> is <see langword="null"/>.</exception>
	public SnippetExpansion Expand(string snippet)
	{
		ArgumentNullException.ThrowIfNull(snippet);
		return ExpandCore(snippet, _getVariableValue);
	}

	private static SnippetExpansion ExpandCore(string snippet, Func<string, string?>? getVariableValue)
	{
		if (snippet.Length == 0 || (snippet.IndexOf('$') < 0 && snippet.IndexOf('\\') < 0))
			return new(snippet, []);

		var builder = new StringBuilder(snippet.Length);
		var placeholders = new List<SnippetPlaceholder>();

		AppendExpanded(
			builder,
			placeholders,
			scanner: new SnippetConstructScanner(snippet),
			snippet,
			startIndex: 0,
			endIndex: snippet.Length,
			depth: 0,
			getVariableValue
		);

		if (placeholders.Count > 1)
		{
			placeholders.Sort(
				static (left, right) =>
				{
					// Index 0 is the final caret stop, so it sorts after every numbered tabstop.
					if (left.Index == 0)
						return right.Index == 0 ? left.Range.Offset.CompareTo(right.Range.Offset) : 1;

					if (right.Index == 0)
						return -1;

					int byIndex = left.Index.CompareTo(right.Index);

					if (byIndex != 0)
						return byIndex;

					// Equal indexes: order by position, then by span length, so placeholders that start at
					// the same offset have one deterministic order even though List.Sort is unstable.
					int byOffset = left.Range.Offset.CompareTo(right.Range.Offset);

					return byOffset != 0 ? byOffset : left.Range.Length.CompareTo(right.Range.Length);
				}
			);
		}

		return new(builder.ToString(), placeholders);
	}

	/// <summary>Appends the visible text of one snippet range and records every placeholder it contains.</summary>
	/// <param name="builder">The builder receiving the visible text.</param>
	/// <param name="placeholders">The list receiving the placeholders.</param>
	/// <param name="scanner">
	/// The scanner that finds where each braced construct of <paramref name="snippet"/> closes.
	/// </param>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="startIndex">The inclusive start index of the range to process.</param>
	/// <param name="endIndex">The exclusive end index of the range to process.</param>
	/// <param name="depth">The nesting depth the range was reached at.</param>
	/// <param name="getVariableValue">
	/// Returns the value of a variable by name,
	/// or <see langword="null"/> for an unknown one, and is <see langword="null"/> when the expansion has no variables.
	/// </param>
	private static void AppendExpanded(
		StringBuilder builder,
		List<SnippetPlaceholder> placeholders,
		SnippetConstructScanner scanner,
		string snippet,
		int startIndex,
		int endIndex,
		int depth,
		Func<string, string?>? getVariableValue
	)
	{
		int index = startIndex;

		// Turns false once a construct fails to close and no close brace follows it in the range: no later construct can close either.
		bool constructsCanClose = true;

		while (index < endIndex)
		{
			char character = snippet[index];

			// Snippet escapes: \$ becomes $, \} becomes }, and \\ becomes \. Any other escape
			// keeps its backslash because the expander does not validate the input.
			if (TryConsumeEscape(snippet, ref index, endIndex, choiceEscapes: false, target: builder))
				continue;

			if (character != '$')
			{
				builder.Append(character);
				index++;

				continue;
			}

			if (SnippetSyntaxProbe.IsBraceOpenAt(snippet, index, endIndex))
			{
				// Every braced construct is unterminated here, so the '$' stays literal without asking where the construct closes.
				if (!constructsCanClose)
				{
					builder.Append(character);
					index++;

					continue;
				}

				int contentStartIndex = index + 2;

				// A digit run followed by '|' starts a choice placeholder; its text runs to the
				// terminating "|}" and may contain '}' as plain text, so it is scanned separately
				// from the brace-depth path.
				if (
					SnippetSyntaxProbe.IsChoiceHeadAt(snippet, contentStartIndex, endIndex, out int digitEndIndex)
					&& SnippetSyntaxProbe.TryParseIndex(snippet, startIndex: contentStartIndex, endIndex: digitEndIndex, value: out int choiceIndex)
					&& choiceIndex > 0
				)
				{
					if (
						TryExpandChoice(
							builder,
							placeholders,
							snippet,
							tabstopIndex: choiceIndex,
							bodyStartIndex: digitEndIndex + 1,
							endIndex,
							out int choiceEndIndex
						)
					)
					{
						index = choiceEndIndex;
						continue;
					}

					// A malformed choice (missing |} terminator or an empty element) stays literal;
					// the '$' is emitted and scanning resumes inside the construct so later escapes and
					// constructs still resolve.
					builder.Append(character);
					index++;

					continue;
				}

				int closeIndex = scanner.FindEnd(contentStartIndex, endIndex, out bool hasCloseBrace);

				if (closeIndex < 0)
				{
					// A ${ without a matching close brace stays literal; the remaining characters
					// are reprocessed individually so nested escapes still resolve.
					builder.Append(character);

					constructsCanClose = hasCloseBrace;
					index++;

					continue;
				}

				if (TryExpandBracedConstruct(builder, placeholders, scanner, snippet, constructStartIndex: index, closeIndex, depth, getVariableValue))
				{
					index = closeIndex + 1;
					continue;
				}

				// A transform that does not apply keeps its source text as written, so the groups of its format create no tabstop.
				if (SnippetSyntaxProbe.TryReadTransformHead(snippet, contentStartIndex, endIndex: closeIndex, regexStartIndex: out _))
				{
					builder.Append(snippet, index, closeIndex + 1 - index);
					index = closeIndex + 1;

					continue;
				}

				// An unsupported or malformed braced body keeps its literal text; the '$' is
				// emitted and scanning resumes inside the construct so nested escapes and
				// constructs still resolve, mirroring the malformed-choice path.
				builder.Append(character);
				index++;

				continue;
			}

			if (
				SnippetSyntaxProbe.TryReadIndex(
					snippet,
					startIndex: index + 1,
					endIndex,
					digitEndIndex: out int digitEnd,
					value: out int tabstopIndex
				)
			)
			{
				AddTabstop(builder, placeholders, tabstopIndex);
				index = digitEnd;

				continue;
			}

			if (
				getVariableValue is not null
				&& TryExpandSimpleVariable(builder, snippet, dollarIndex: index, endIndex, getVariableValue, nextIndex: out int variableEndIndex)
			)
			{
				index = variableEndIndex;
				continue;
			}

			// A lone $ or an unrepresentable tabstop index stays literal.
			builder.Append(character);
			index++;
		}
	}

	/// <summary>Consumes one escape sequence at <paramref name="index"/> when the character is a backslash.</summary>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="index">The current scan index; advanced past the consumed characters.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="choiceEscapes">Whether <c>\,</c> and <c>\|</c> are escapes.</param>
	/// <param name="target">The builder receiving the resolved character.</param>
	/// <returns>
	/// <see langword="true"/> when the character was a backslash and the scan
	/// index was consumed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The shared snippet escapes are <c>\$</c>, <c>\}</c>, and <c>\\</c>.
	/// When <paramref name="choiceEscapes"/> is set, the choice-text escapes
	/// <c>\,</c> and <c>\|</c> apply too. Any other escape keeps its backslash and consumes only the backslash,
	/// because the expander does not validate the input.
	/// </remarks>
	private static bool TryConsumeEscape(string snippet, ref int index, int endIndex, bool choiceEscapes, StringBuilder target)
	{
		if (!SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
			return false;

		char escapedCharacter = snippet[index + 1];

		if (escapedCharacter is '$' or '}' or '\\' || (choiceEscapes && escapedCharacter is ',' or '|'))
		{
			target.Append(escapedCharacter);
			index += 2;

			return true;
		}

		target.Append('\\');
		index++;

		return true;
	}

	/// <summary>
	/// Expands one tabstop or default-text construct (<c>${n}</c> or <c>${n:default}</c>) whose close brace
	/// is already known.
	/// </summary>
	/// <param name="builder">The builder receiving the visible text.</param>
	/// <param name="placeholders">The list receiving the placeholders.</param>
	/// <param name="scanner">
	/// The scanner that finds where each braced construct of <paramref name="snippet"/> closes.
	/// </param>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="constructStartIndex">The index of the construct's <c>$</c> character.</param>
	/// <param name="closeIndex">The index of the construct's close brace.</param>
	/// <param name="depth">The nesting depth of the enclosing range.</param>
	/// <param name="getVariableValue">
	/// Returns the value of a variable by name,
	/// or <see langword="null"/> for an unknown one, and is <see langword="null"/> when the expansion has no variables.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the construct was expanded; <see langword="false"/> when the body
	/// is outside the supported subset (or too deeply nested) and must stay literal.
	/// </returns>
	private static bool TryExpandBracedConstruct(
		StringBuilder builder,
		List<SnippetPlaceholder> placeholders,
		SnippetConstructScanner scanner,
		string snippet,
		int constructStartIndex,
		int closeIndex,
		int depth,
		Func<string, string?>? getVariableValue
	)
	{
		int contentStartIndex = constructStartIndex + 2;

		if (
			!SnippetSyntaxProbe.TryReadIndex(
				snippet,
				startIndex: contentStartIndex,
				endIndex: closeIndex,
				out int digitEndIndex,
				value: out int tabstopIndex
			)
		)
		{
			return getVariableValue is not null
				&& TryExpandVariable(builder, placeholders, scanner, snippet, constructStartIndex, closeIndex, depth, getVariableValue);
		}

		if (digitEndIndex == closeIndex)
		{
			// ${n} - a plain tabstop.
			AddTabstop(builder, placeholders, tabstopIndex);
			return true;
		}

		if (snippet[digitEndIndex] != ':' || depth >= MaxNestingDepth)
			return false;

		// ${n:default} - the default text may contain nested placeholders.
		int textStart = builder.Length;

		AppendExpanded(builder, placeholders, scanner, snippet, startIndex: digitEndIndex + 1, endIndex: closeIndex, depth: depth + 1, getVariableValue);

		placeholders.Add(new(tabstopIndex, TextRange.FromBounds(textStart, builder.Length), null));
		return true;
	}

	/// <summary>Expands <c>$NAME</c> when the host knows the variable.</summary>
	/// <param name="builder">The builder receiving the visible text.</param>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="dollarIndex">The index of the <c>$</c> character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="getVariableValue">
	/// Returns the value of a variable by name, or <see langword="null"/> for an unknown one.
	/// </param>
	/// <param name="nextIndex">
	/// Receives the index after the name when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the name is a variable
	/// the host knows; otherwise, <see langword="false"/> and the text stays literal.
	/// </returns>
	private static bool TryExpandSimpleVariable(
		StringBuilder builder,
		string snippet,
		int dollarIndex,
		int endIndex,
		Func<string, string?> getVariableValue,
		out int nextIndex
	)
	{
		int nameStart = dollarIndex + 1;

		nextIndex = SnippetSyntaxProbe.ScanVariableName(snippet, nameStart, endIndex);

		if (nextIndex == nameStart || getVariableValue(snippet[nameStart..nextIndex]) is not { } value)
			return false;

		builder.Append(value);
		return true;
	}

	/// <summary>
	/// Expands <c>${NAME}</c>, <c>${NAME:default}</c> or <c>${NAME/regex/format/options}</c> whose close brace
	/// is already known.
	/// </summary>
	/// <param name="builder">The builder receiving the visible text.</param>
	/// <param name="placeholders">The list receiving the placeholders of a default text.</param>
	/// <param name="scanner">
	/// The scanner that finds where each braced construct of <paramref name="snippet"/> closes.
	/// </param>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="constructStartIndex">The index of the construct's <c>$</c> character.</param>
	/// <param name="closeIndex">The index of the construct's close brace.</param>
	/// <param name="depth">The nesting depth of the enclosing range.</param>
	/// <param name="getVariableValue">
	/// Returns the value of a variable by name, or <see langword="null"/> for an unknown one.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the construct was expanded; otherwise, <see langword="false"/> and it stays literal.
	/// </returns>
	private static bool TryExpandVariable(
		StringBuilder builder,
		List<SnippetPlaceholder> placeholders,
		SnippetConstructScanner scanner,
		string snippet,
		int constructStartIndex,
		int closeIndex,
		int depth,
		Func<string, string?> getVariableValue
	)
	{
		int nameStart = constructStartIndex + 2;
		int nameEnd = SnippetSyntaxProbe.ScanVariableName(snippet, nameStart, closeIndex);

		if (nameEnd == nameStart)
			return false;

		string? value = getVariableValue(snippet[nameStart..nameEnd]);

		if (nameEnd == closeIndex)
		{
			if (value is null)
				return false;

			builder.Append(value);
			return true;
		}

		if (snippet[nameEnd] == ':' && depth < MaxNestingDepth)
		{
			if (!string.IsNullOrEmpty(value))
			{
				builder.Append(value);
				return true;
			}

			AppendExpanded(builder, placeholders, scanner, snippet, startIndex: nameEnd + 1, endIndex: closeIndex, depth: depth + 1, getVariableValue);
			return true;
		}

		if (
			snippet[nameEnd] != '/'
			|| value is null
			|| !SnippetTransform.TryParse(snippet, startIndex: nameEnd + 1, endIndex: closeIndex, out SnippetTransform? transform)
		)
		{
			return false;
		}

		if (!transform.TryApply(value, out string transformed))
			return false;

		builder.Append(transformed);
		return true;
	}

	/// <summary>
	/// Expands a choice placeholder whose text runs from the first choice to the first unescaped <c>|}</c> terminator.
	/// </summary>
	/// <param name="builder">The builder receiving the visible text (the first choice).</param>
	/// <param name="placeholders">The list receiving the placeholder.</param>
	/// <param name="snippet">The full snippet text.</param>
	/// <param name="tabstopIndex">The parsed tabstop index.</param>
	/// <param name="bodyStartIndex">The index of the first choice character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="choiceEndIndex">
	/// Receives the exclusive end of the expanded choice construct (the index after the terminating <c>|}</c>)
	/// when the method returns <see langword="true"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the body is a well-formed choice list, with at least one element,
	/// every element non-empty, and a <c>|}</c> terminator; otherwise, <see langword="false"/> when the terminating
	/// <c>|}</c> is missing, an element is empty, or a <c>|</c> that is not the terminator appears, and the construct
	/// must stay literal.
	/// </returns>
	private static bool TryExpandChoice(
		StringBuilder builder,
		List<SnippetPlaceholder> placeholders,
		string snippet,
		int tabstopIndex,
		int bodyStartIndex,
		int endIndex,
		out int choiceEndIndex
	)
	{
		var choices = new List<string>();
		var choice = new StringBuilder();

		int index = bodyStartIndex;

		while (index < endIndex)
		{
			char character = snippet[index];

			// Choice text resolves \, and \| on top of the shared snippet escapes; any other
			// escape keeps its backslash.
			if (TryConsumeEscape(snippet, ref index, endIndex, choiceEscapes: true, target: choice))
				continue;

			if (character == ',')
			{
				// Empty choice elements are not part of the supported subset: a choice with an empty
				// element is not a valid choice, so the whole construct stays literal.
				if (choice.Length == 0)
				{
					choiceEndIndex = 0;
					return false;
				}

				choices.Add(choice.ToString());
				choice.Clear();
				index++;

				continue;
			}

			if (character == '|')
			{
				// Only "|}" terminates the choice list; any other '|' makes the construct malformed.
				if (!SnippetSyntaxProbe.IsChoiceTerminatorAt(snippet, index, endIndex))
				{
					choiceEndIndex = 0;
					return false;
				}

				if (choice.Length == 0)
				{
					choiceEndIndex = 0;
					return false;
				}

				choices.Add(choice.ToString());

				int textStart = builder.Length;

				builder.Append(choices[0]);
				placeholders.Add(new(tabstopIndex, TextRange.FromBounds(textStart, builder.Length), choices));
				choiceEndIndex = index + 2;

				return true;
			}

			// A '}' that is not preceded by '|' is plain choice text.
			choice.Append(character);
			index++;
		}

		choiceEndIndex = 0;
		return false;
	}

	/// <summary>Records a zero-length tabstop at the current end of the visible text.</summary>
	/// <param name="builder">The builder holding the visible text so far.</param>
	/// <param name="placeholders">The list receiving the placeholder.</param>
	/// <param name="tabstopIndex">The parsed tabstop index.</param>
	private static void AddTabstop(StringBuilder builder, List<SnippetPlaceholder> placeholders, int tabstopIndex) =>
		placeholders.Add(new(tabstopIndex, new TextRange(builder.Length, 0), null));
}
