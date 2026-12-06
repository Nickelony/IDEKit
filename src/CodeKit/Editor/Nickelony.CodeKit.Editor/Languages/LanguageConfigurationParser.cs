using System.Text.Json;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Reads the <c>language-configuration.json</c> format of Visual Studio Code
/// into a <see cref="LanguageConfiguration"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The reader accepts the comments and trailing commas that the format allows. A pattern is a string,
/// or an object with a <c>pattern</c> and <c>flags</c> member, and the flags <c>i</c>, <c>m</c>, and <c>s</c> set
/// the matching options, so a pattern of Visual Studio Code runs as a .NET pattern. Every pattern gets a match timeout,
/// because a pattern of a file that a user adds runs on the thread of the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// The reader takes the members that the editor has a feature for: <c>comments</c>, <c>brackets</c>,
/// <c>autoClosingPairs</c> with <c>notIn</c>, <c>autoCloseBefore</c>, <c>surroundingPairs</c>, <c>wordPattern</c>,
/// <c>indentationRules</c>, <c>folding</c>, and <c>onEnterRules</c>. A missing pair list falls back as the format says:
/// <c>autoClosingPairs</c> to <c>brackets</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The string literals, which comment scanning needs, come from the pairs whose opening and closing
/// token are one quote. A <c>stringLiterals</c> member names them outright with <c>double</c>, <c>single</c>,
/// <c>backtick</c>, <c>tripleDouble</c>, <c>tripleSingle</c>, <c>longBracket</c>, and <c>verbatimDouble</c>;
/// Visual Studio Code ignores that member. The other members, such as <c>colorizedBracketPairs</c>, are ignored.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class LanguageConfigurationParser
{
	private static readonly TimeSpan s_matchTimeout = TimeSpan.FromMilliseconds(250);

	private static readonly JsonDocumentOptions s_documentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	/// <summary>Reads a language configuration from its JSON text and throws when the text is malformed.</summary>
	/// <param name="json">The text of the file.</param>
	/// <returns>
	/// The configuration the file declares; a file with no known member gives a configuration that declares nothing.
	/// </returns>
	/// <remarks>
	/// A host that reads a file that a user edits calls <see cref="Read"/>, which returns the same fault as a result.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">
	/// The text is not JSON, the document is not an object, a member has another shape
	/// than the format gives it, or a pattern is not a regular expression that .NET accepts. The message names
	/// the member.
	/// </exception>
	public static LanguageConfiguration Parse(string json)
	{
		LanguageConfigurationReadResult result = Read(json);

		if (!result.Succeeded)
			throw new FormatException(result.Issue.Message, result.Issue.Exception);

		return result.Configuration;
	}

	/// <summary>Reads a language configuration from its JSON text and returns a malformed file as an issue.</summary>
	/// <param name="json">The text of the file.</param>
	/// <returns>
	/// The configuration the file declares, or the issue that stopped the read, which names the member and carries the
	/// exception that the reader caught.
	/// </returns>
	/// <remarks>
	/// A file that a user adds or edits is an expected failure, so the fault is a result and not an exception, as
	/// <c>ColorThemeReader.Read</c> of <c>Nickelony.CodeKit.ColorThemes</c> returns it. The issue holds a text that is not JSON,
	/// a document that is not an object, a member of the wrong shape and a pattern that .NET rejects.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
	public static LanguageConfigurationReadResult Read(string json)
	{
		ArgumentNullException.ThrowIfNull(json);

		try
		{
			return new LanguageConfigurationReadResult(Build(json), issue: null);
		}
		catch (LanguageFormatException exception)
		{
			return new LanguageConfigurationReadResult(configuration: null, exception.Issue);
		}
	}

	private static LanguageConfiguration Build(string json)
	{
		using JsonDocument document = Open(json);
		JsonElement root = document.RootElement;

		if (root.ValueKind != JsonValueKind.Object)
			throw Malformed("(document)", "an object");

		List<PairEntry>? brackets = Optional(root, "brackets") is { } bracketsElement ? ReadPairs(bracketsElement, "brackets") : null;

		List<PairEntry>? autoClosing = Optional(root, "autoClosingPairs") is { } autoClosingElement
			? ReadPairs(autoClosingElement, "autoClosingPairs")
			: null;

		List<PairEntry>? surrounding = Optional(root, "surroundingPairs") is { } surroundingElement
			? ReadPairs(surroundingElement, "surroundingPairs")
			: null;

		StringLiteralStyles? declaredStyles = Optional(root, "stringLiterals") is { } stylesElement ? ReadStringLiterals(stylesElement) : null;
		StringLiteralStyles styles = declaredStyles ?? DeriveStringLiterals(brackets, autoClosing, surrounding);

		return new LanguageConfiguration
		{
			Comments = Optional(root, "comments") is { } commentsElement
				? ReadComments(commentsElement, styles)
				: new CommentSyntax(null, null, styles),

			Brackets = ReadBrackets(brackets),
			AutoClosingPairs = ReadAutoClosingPairs(autoClosing ?? brackets, surrounding),
			AutoCloseBefore = Optional(root, "autoCloseBefore") is { } beforeElement ? ReadString(beforeElement, "autoCloseBefore") : null,
			WordPattern = Optional(root, "wordPattern") is { } wordElement ? ReadPattern(wordElement, "wordPattern") : null,
			IndentationRules = Optional(root, "indentationRules") is { } rulesElement ? ReadIndentationRules(rulesElement) : null,
			Folding = Optional(root, "folding") is { } foldingElement ? ReadFolding(foldingElement) : null,
			OnEnterRules = Optional(root, "onEnterRules") is { } enterElement ? ReadOnEnterRules(enterElement) : [],
		};
	}

	private static JsonDocument Open(string json)
	{
		try
		{
			return JsonDocument.Parse(json.TrimStart('﻿'), s_documentOptions);
		}
		catch (JsonException exception)
		{
			throw new LanguageFormatException("(document)", $"The language configuration is not valid JSON: {exception.Message}", exception);
		}
	}

	private static CommentSyntax ReadComments(JsonElement element, StringLiteralStyles styles)
	{
		ValidateKind(element, kind: JsonValueKind.Object, path: "comments", expected: "an object");

		string? line = null;
		BlockCommentSyntax? block = null;

		if (Optional(element, "lineComment") is { } lineElement)
		{
			// A later release of the format gives the delimiter as an object that also says whether the toggle indents it.
			JsonElement delimiter =
				lineElement.ValueKind == JsonValueKind.Object && Optional(lineElement, "comment") is { } comment ? comment : lineElement;

			line = ReadString(delimiter, "comments.lineComment");
		}

		if (Optional(element, "blockComment") is { } blockElement)
		{
			ValidateKind(
				element: blockElement,
				kind: JsonValueKind.Array,
				path: "comments.blockComment",
				expected: "an array of the opening and the closing delimiter"
			);

			if (blockElement.GetArrayLength() != 2)
				throw Malformed("comments.blockComment", "an array of the opening and the closing delimiter");

			string open = ReadString(blockElement[0], "comments.blockComment[0]");
			string close = ReadString(blockElement[1], "comments.blockComment[1]");

			if (string.IsNullOrWhiteSpace(open) || string.IsNullOrWhiteSpace(close))
				throw Malformed("comments.blockComment", "a pair of delimiters that are not blank");

			block = new BlockCommentSyntax(open, close);
		}

		return new CommentSyntax(line, block, styles);
	}

	private static List<PairEntry> ReadPairs(JsonElement element, string path)
	{
		ValidateKind(element, kind: JsonValueKind.Array, path, expected: "an array of pairs");

		List<PairEntry> pairs = [];
		int index = 0;

		foreach (JsonElement item in element.EnumerateArray())
		{
			string itemPath = $"{path}[{index++}]";
			string open;
			string close;

			AutoClosingScopeKinds notIn = AutoClosingScopeKinds.None;

			if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() == 2)
			{
				open = ReadString(item[0], $"{itemPath}[0]");
				close = ReadString(item[1], $"{itemPath}[1]");
			}
			else if (item.ValueKind == JsonValueKind.Object)
			{
				open = ReadString(Required(item, "open", itemPath), $"{itemPath}.open");
				close = ReadString(Required(item, "close", itemPath), $"{itemPath}.close");

				if (Optional(item, "notIn") is { } notInElement)
					notIn = ReadNotIn(notInElement, $"{itemPath}.notIn");
			}
			else
			{
				throw Malformed(itemPath, "a pair of an opening and a closing token, as an array or as an object");
			}

			if (open.Length == 0 || close.Length == 0)
				throw Malformed(itemPath, "a pair whose tokens are not empty");

			pairs.Add(new PairEntry(open, close, notIn));
		}

		return pairs;
	}

	private static AutoClosingScopeKinds ReadNotIn(JsonElement element, string path)
	{
		ValidateKind(element, kind: JsonValueKind.Array, path, expected: "an array of the names string and comment");

		AutoClosingScopeKinds kinds = AutoClosingScopeKinds.None;
		int index = 0;

		foreach (JsonElement item in element.EnumerateArray())
		{
			// The format also names regex, which the editor has no scope for, so such a scope does not stop a pair.
			kinds |= ReadString(item, $"{path}[{index++}]") switch
			{
				"string" => AutoClosingScopeKinds.StringLiteral,
				"comment" => AutoClosingScopeKinds.Comment,
				_ => AutoClosingScopeKinds.None,
			};
		}

		return kinds;
	}

	private static IReadOnlyList<BracketPair> ReadBrackets(List<PairEntry>? brackets)
	{
		if (brackets is null)
			return [];

		return
		[
			.. brackets
				.Where(static pair => pair.Open.Length == 1 && pair.Close.Length == 1 && pair.Open != pair.Close)
				.Select(static pair => new BracketPair(pair.Open[0], pair.Close[0])),
		];
	}

	private static List<AutoClosingPair> ReadAutoClosingPairs(List<PairEntry>? declared, List<PairEntry>? surrounding)
	{
		if (declared is null)
			return [];

		List<AutoClosingPair> pairs = [];

		foreach (PairEntry pair in declared)
		{
			bool isQuote = string.Equals(pair.Open, pair.Close, StringComparison.Ordinal);

			pairs.Add(
				new AutoClosingPair(pair.Open, pair.Close)
				{
					Kind = isQuote ? AutoClosingPairKind.Quote : AutoClosingPairKind.Bracket,
					SuppressAfterWordCharacter = isQuote,
					// The format wraps a selection by the surrounding pairs alone, and every pair wraps when the file lists none.
					WrapSelection = surrounding is null || surrounding.Any(other => other.Open == pair.Open && other.Close == pair.Close),
					NotIn = pair.NotIn,
				}
			);
		}

		return pairs;
	}

	private static StringLiteralStyles DeriveStringLiterals(params List<PairEntry>?[] lists)
	{
		StringLiteralStyles styles = StringLiteralStyles.None;

		foreach (List<PairEntry>? list in lists)
		{
			if (list is null)
				continue;

			foreach (PairEntry pair in list)
			{
				if (!string.Equals(pair.Open, pair.Close, StringComparison.Ordinal))
					continue;

				styles |= pair.Open switch
				{
					"\"" => StringLiteralStyles.DoubleQuoted,
					"'" => StringLiteralStyles.SingleQuoted,
					"`" => StringLiteralStyles.BacktickQuoted,
					"\"\"\"" => StringLiteralStyles.TripleDoubleQuoted,
					"'''" => StringLiteralStyles.TripleSingleQuoted,
					_ => StringLiteralStyles.None,
				};
			}
		}

		return styles;
	}

	private static StringLiteralStyles ReadStringLiterals(JsonElement element)
	{
		ValidateKind(element, kind: JsonValueKind.Array, path: "stringLiterals", expected: "an array of style names");

		StringLiteralStyles styles = StringLiteralStyles.None;
		int index = 0;

		foreach (JsonElement item in element.EnumerateArray())
		{
			string path = $"stringLiterals[{index++}]";

			styles |= ReadString(item, path) switch
			{
				"double" => StringLiteralStyles.DoubleQuoted,
				"single" => StringLiteralStyles.SingleQuoted,
				"backtick" => StringLiteralStyles.BacktickQuoted,
				"tripleDouble" => StringLiteralStyles.TripleDoubleQuoted,
				"tripleSingle" => StringLiteralStyles.TripleSingleQuoted,
				"longBracket" => StringLiteralStyles.LongBracketQuoted,
				"verbatimDouble" => StringLiteralStyles.VerbatimDoubleQuoted,
				_ => throw Malformed(path, "one of double, single, backtick, tripleDouble, tripleSingle, longBracket and verbatimDouble"),
			};
		}

		return styles;
	}

	private static LanguageIndentationRules ReadIndentationRules(JsonElement element)
	{
		ValidateKind(element, kind: JsonValueKind.Object, path: "indentationRules", expected: "an object");

		return new LanguageIndentationRules
		{
			IncreaseIndentPattern = ReadOptionalPattern(element, "increaseIndentPattern", "indentationRules"),
			DecreaseIndentPattern = ReadOptionalPattern(element, "decreaseIndentPattern", "indentationRules"),
			IndentNextLinePattern = ReadOptionalPattern(element, "indentNextLinePattern", "indentationRules"),
			UnindentedLinePattern = ReadOptionalPattern(element, "unIndentedLinePattern", "indentationRules"),
		};
	}

	private static LanguageFoldingRules ReadFolding(JsonElement element)
	{
		ValidateKind(element, kind: JsonValueKind.Object, path: "folding", expected: "an object");

		Regex? start = null;
		Regex? end = null;

		if (Optional(element, "markers") is { } markers)
		{
			ValidateKind(element: markers, kind: JsonValueKind.Object, path: "folding.markers", expected: "an object with a start and an end pattern");

			start = ReadOptionalPattern(markers, "start", "folding.markers");
			end = ReadOptionalPattern(markers, "end", "folding.markers");
		}

		bool offSide = false;

		if (Optional(element, "offSide") is { } offSideElement)
		{
			if (offSideElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
				throw Malformed("folding.offSide", "true or false");

			offSide = offSideElement.GetBoolean();
		}

		return new LanguageFoldingRules
		{
			MarkerStart = start,
			MarkerEnd = end,
			OffSide = offSide,
		};
	}

	private static List<LanguageOnEnterRule> ReadOnEnterRules(JsonElement element)
	{
		ValidateKind(element, kind: JsonValueKind.Array, path: "onEnterRules", expected: "an array of rules");

		List<LanguageOnEnterRule> rules = [];
		int index = 0;

		foreach (JsonElement item in element.EnumerateArray())
		{
			string path = $"onEnterRules[{index++}]";
			ValidateKind(element: item, kind: JsonValueKind.Object, path, expected: "an object");

			JsonElement action = Required(item, "action", path);
			ValidateKind(element: action, kind: JsonValueKind.Object, path: $"{path}.action", expected: "an object");

			string? appendText = Optional(action, "appendText") is { } append ? ReadString(append, $"{path}.action.appendText") : null;

			EnterAction enter = ReadString(Required(action, "indent", $"{path}.action"), $"{path}.action.indent") switch
			{
				"none" => EnterAction.None,
				"indent" => EnterAction.Indent,
				"indentOutdent" => EnterAction.IndentOutdent,
				"outdent" => EnterAction.Outdent,
				_ => throw Malformed($"{path}.action.indent", "one of none, indent, indentOutdent and outdent"),
			};

			rules.Add(
				new LanguageOnEnterRule(ReadPattern(Required(item, "beforeText", path), $"{path}.beforeText"))
				{
					AfterText = ReadOptionalPattern(item, "afterText", path),
					PreviousLineText = ReadOptionalPattern(item, "previousLineText", path),
					Action = enter with { AppendText = appendText },
				}
			);
		}

		return rules;
	}

	private static Regex? ReadOptionalPattern(JsonElement owner, string name, string ownerPath) =>
		Optional(owner, name) is { } element ? ReadPattern(element, $"{ownerPath}.{name}") : null;

	private static Regex ReadPattern(JsonElement element, string path)
	{
		string pattern;
		RegexOptions options = RegexOptions.CultureInvariant;

		switch (element.ValueKind)
		{
			case JsonValueKind.String:
				pattern = element.GetString() ?? string.Empty;
				break;

			case JsonValueKind.Object:
				pattern = ReadString(Required(element, "pattern", path), $"{path}.pattern");

				if (Optional(element, "flags") is { } flags)
				{
					foreach (char flag in ReadString(flags, $"{path}.flags"))
					{
						// The flags g, u and y change how a script reads a pattern and mean nothing to a line match.
						options |= flag switch
						{
							'i' => RegexOptions.IgnoreCase,
							'm' => RegexOptions.Multiline,
							's' => RegexOptions.Singleline,
							_ => RegexOptions.None,
						};
					}
				}

				break;

			default:
				throw Malformed(path, "a pattern string, or an object with a pattern member");
		}

		try
		{
			return new Regex(pattern, options, s_matchTimeout);
		}
		catch (ArgumentException exception)
		{
			throw new LanguageFormatException(
				path,
				$"The language configuration member '{path}' is not a regular expression that .NET accepts: {exception.Message}",
				exception
			);
		}
	}

	// A member that is null counts as missing, as JavaScript reads it.
	private static JsonElement? Optional(JsonElement owner, string name) =>
		owner.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null ? value : null;

	private static JsonElement Required(JsonElement owner, string name, string ownerPath) =>
		Optional(owner, name)
		?? throw new LanguageFormatException(ownerPath, $"The language configuration member '{ownerPath}' has no '{name}' member.");

	private static string ReadString(JsonElement element, string path)
	{
		if (element.ValueKind != JsonValueKind.String)
			throw Malformed(path, "a string");

		return element.GetString() ?? string.Empty;
	}

	private static void ValidateKind(JsonElement element, JsonValueKind kind, string path, string expected)
	{
		if (element.ValueKind != kind)
			throw Malformed(path, expected);
	}

	private static LanguageFormatException Malformed(string path, string expected)
		=> new(path, $"The language configuration member '{path}' must be {expected}.");

	private readonly record struct PairEntry(string Open, string Close, AutoClosingScopeKinds NotIn);
}
