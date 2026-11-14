using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies that the reader of the language-configuration format of Visual Studio Code feeds the features the editor has.</summary>
[TestClass]
public sealed class LanguageConfigurationParserTests
{
	// The file that the Lua extension of Visual Studio Code ships, with its comments and its tabs.
	private const string VsCodeLua = """
		{
			"comments": {
				"lineComment": "--",
				"blockComment": [ "--[[", "]]" ]
			},
			"brackets": [
				["{", "}"],
				["[", "]"],
				["(", ")"]
			],
			"autoClosingPairs": [
				["{", "}"],
				["[", "]"],
				["(", ")"],
				{ "open": "\"", "close": "\"", "notIn": ["string"] },
				{ "open": "'", "close": "'", "notIn": ["string"] }
			],
			"surroundingPairs": [
				["{", "}"],
				["[", "]"],
				["(", ")"],
				["\"", "\""],
				["'", "'"]
			],
			"indentationRules": {
				"increaseIndentPattern": "^((?!(\\-\\-)).)*((\\b(else|function|then|do|repeat)\\b((?!\\b(end|until)\\b).)*)|(\\{\\s*))$",
				"decreaseIndentPattern": "^\\s*((\\b(elseif|else|end|until)\\b)|(\\})|(\\)))"
			}
		}
		""";

	[TestMethod]
	public void TheLuaFileOfVisualStudioCode_GivesTheCommentSyntax()
	{
		CommentSyntax comments = LanguageConfigurationParser.Parse(VsCodeLua).Comments;

		Assert.AreEqual("--", comments.LineCommentDelimiter);
		Assert.AreEqual(new BlockCommentSyntax("--[[", "]]"), comments.BlockComments);
		Assert.AreEqual(StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted, comments.StringStyle);
	}

	[TestMethod]
	public void TheLuaFileOfVisualStudioCode_GivesTheBracketsThePairsAndTheScopesTheyStayOutOf()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse(VsCodeLua);

		CollectionAssert.AreEqual(new[] { BracketPair.Braces, BracketPair.Brackets, BracketPair.Parentheses }, configuration.Brackets.ToArray());
		CollectionAssert.AreEqual(new[] { "{", "[", "(", "\"", "'" }, configuration.AutoClosingPairs.Select(pair => pair.Open).ToArray());

		Assert.AreEqual(AutoClosingScopeKinds.None, configuration.AutoClosingPairs[0].NotIn);
		Assert.AreEqual(AutoClosingScopeKinds.StringLiteral, configuration.AutoClosingPairs[3].NotIn);
		Assert.AreEqual(AutoClosingPairKind.Quote, configuration.AutoClosingPairs[3].Kind);
		Assert.AreEqual(AutoClosingPairKind.Bracket, configuration.AutoClosingPairs[0].Kind);
		Assert.IsTrue(configuration.AutoClosingPairs[3].SuppressAfterWordCharacter);
	}

	[TestMethod]
	public void TheLuaFileOfVisualStudioCode_GivesTheIndentationRules()
	{
		LanguageIndentationRules rules = LanguageConfigurationParser.Parse(VsCodeLua).IndentationRules!;

		Assert.IsTrue(rules.IncreaseIndentPattern!.IsMatch("local function f()"));
		Assert.IsTrue(rules.IncreaseIndentPattern.IsMatch("if x then"));
		Assert.IsFalse(rules.IncreaseIndentPattern.IsMatch("x = 1"));
		Assert.IsTrue(rules.DecreaseIndentPattern!.IsMatch("  end"));
		Assert.IsNull(rules.IndentNextLinePattern);
		Assert.IsNull(rules.UnindentedLinePattern);
	}

	[TestMethod]
	public void AFileWithComments_AndTrailingCommas_IsRead()
	{
		const string json = """
			{
				// a line comment
				"comments": { "lineComment": "#", /* a block comment */ },
				"brackets": [ ["(", ")"], ],
			}
			""";

		LanguageConfiguration configuration = LanguageConfigurationParser.Parse(json);

		Assert.AreEqual("#", configuration.Comments.LineCommentDelimiter);
		Assert.HasCount(1, configuration.Brackets);
	}

	[TestMethod]
	public void AFileWithAByteOrderMark_IsRead() =>
		Assert.AreEqual("#", LanguageConfigurationParser.Parse("﻿{ \"comments\": { \"lineComment\": \"#\" } }").Comments.LineCommentDelimiter);

	[TestMethod]
	public void AnEmptyObject_DeclaresNothing()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse("{}");

		Assert.AreEqual(default(CommentSyntax), configuration.Comments);
		Assert.IsEmpty(configuration.Brackets);
		Assert.IsEmpty(configuration.AutoClosingPairs);
		Assert.IsEmpty(configuration.OnEnterRules);
		Assert.IsNull(configuration.WordPattern);
		Assert.IsNull(configuration.Folding);
		Assert.IsNull(configuration.IndentationRules);
		Assert.IsNull(configuration.AutoCloseBefore);
	}

	[TestMethod]
	public void ALineCommentGivenAsAnObject_UsesItsComment() =>
		Assert.AreEqual("//", LanguageConfigurationParser.Parse("""{ "comments": { "lineComment": { "comment": "//", "noIndent": true } } }""").Comments.LineCommentDelimiter);

	[TestMethod]
	public void AMissingAutoClosingList_FallsBackToTheBrackets()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse("""{ "brackets": [ ["(", ")"], ["begin", "end"] ] }""");

		CollectionAssert.AreEqual(new[] { "(", "begin" }, configuration.AutoClosingPairs.Select(pair => pair.Open).ToArray());

		// A bracket of several characters has no place in a list of characters.
		CollectionAssert.AreEqual(new[] { BracketPair.Parentheses }, configuration.Brackets.ToArray());
	}

	[TestMethod]
	public void TheSurroundingPairs_DecideWhichPairsWrapASelection()
	{
		const string json = """
			{
				"autoClosingPairs": [ ["(", ")"], ["{", "}"] ],
				"surroundingPairs": [ ["(", ")"] ]
			}
			""";

		LanguageConfiguration configuration = LanguageConfigurationParser.Parse(json);

		Assert.IsTrue(configuration.AutoClosingPairs[0].WrapSelection);
		Assert.IsFalse(configuration.AutoClosingPairs[1].WrapSelection);
	}

	[TestMethod]
	public void WithNoSurroundingPairs_EveryPairWrapsASelection() =>
		Assert.IsTrue(LanguageConfigurationParser.Parse("""{ "autoClosingPairs": [ ["(", ")"] ] }""").AutoClosingPairs[0].WrapSelection);

	[TestMethod]
	public void ANotInThatNamesRegex_StopsNothing()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse("""{ "autoClosingPairs": [ { "open": "/", "close": "/", "notIn": ["comment", "regex"] } ] }""");
		Assert.AreEqual(AutoClosingScopeKinds.Comment, configuration.AutoClosingPairs[0].NotIn);
	}

	[TestMethod]
	[DataRow("""["\"", "\""]""", StringLiteralStyles.DoubleQuoted, DisplayName = "ADoubleQuotePairIsADoubleQuotedString")]
	[DataRow("""["'", "'"]""", StringLiteralStyles.SingleQuoted, DisplayName = "ASingleQuotePairIsASingleQuotedString")]
	[DataRow("""["`", "`"]""", StringLiteralStyles.BacktickQuoted, DisplayName = "ABacktickPairIsABacktickString")]
	[DataRow("""["\"\"\"", "\"\"\""]""", StringLiteralStyles.TripleDoubleQuoted, DisplayName = "ATripleQuotePairIsATripleQuotedString")]
	[DataRow("""["(", ")"]""", StringLiteralStyles.None, DisplayName = "ABracketPairIsNoString")]
	public void TheStringLiterals_AreDerivedFromTheQuotePairs(string pair, StringLiteralStyles expected) =>
		Assert.AreEqual(expected, LanguageConfigurationParser.Parse($$"""{ "autoClosingPairs": [ {{pair}} ] }""").Comments.StringStyle);

	[TestMethod]
	public void TheStringLiteralsMember_OverridesTheDerivedStyles()
	{
		const string json = """
			{
				"comments": { "lineComment": "--" },
				"autoClosingPairs": [ ["\"", "\""] ],
				"stringLiterals": ["double", "longBracket", "verbatimDouble"]
			}
			""";

		Assert.AreEqual(
			StringLiteralStyles.DoubleQuoted | StringLiteralStyles.LongBracketQuoted | StringLiteralStyles.VerbatimDoubleQuoted,
			LanguageConfigurationParser.Parse(json).Comments.StringStyle
		);
	}

	[TestMethod]
	public void TheWordPattern_FoldsItsFlagsIntoTheOptions()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse("""{ "wordPattern": { "pattern": "[a-z]+", "flags": "iu" } }""");

		Assert.IsTrue(configuration.WordPattern!.IsMatch("ABC"));
		Assert.IsTrue(configuration.WordPattern.Options.HasFlag(RegexOptions.IgnoreCase));
	}

	[TestMethod]
	public void TheFoldingMember_GivesTheMarkersAndTheOffSideRule()
	{
		const string json = """{ "folding": { "offSide": true, "markers": { "start": "^\\s*#region\\b", "end": "^\\s*#endregion\\b" } } }""";

		LanguageFoldingRules folding = LanguageConfigurationParser.Parse(json).Folding!;

		Assert.IsTrue(folding.OffSide);
		Assert.IsTrue(folding.MarkerStart!.IsMatch("  #region x"));
		Assert.IsTrue(folding.MarkerEnd!.IsMatch("#endregion"));
	}

	[TestMethod]
	public void TheOnEnterRules_GiveTheirPatternsAndTheirAction()
	{
		const string json = """
			{
				"onEnterRules": [
					{
						"beforeText": "^\\s*/\\*\\*(?!/)([^\\*]|\\*(?!/))*$",
						"afterText": "^\\s*\\*/$",
						"previousLineText": "^x",
						"action": { "indent": "indentOutdent", "appendText": " * ", "removeText": 1 }
					},
					{ "beforeText": "^\\s*$", "action": { "indent": "none" } }
				]
			}
			""";

		IReadOnlyList<LanguageOnEnterRule> rules = LanguageConfigurationParser.Parse(json).OnEnterRules;

		Assert.HasCount(2, rules);
		Assert.IsTrue(rules[0].BeforeText.IsMatch("/** doc"));
		Assert.IsTrue(rules[0].AfterText!.IsMatch(" */"));
		Assert.IsTrue(rules[0].PreviousLineText!.IsMatch("x"));
		Assert.AreEqual(EnterAction.IndentOutdent with { AppendText = " * " }, rules[0].Action);
		Assert.IsNull(rules[1].AfterText);
		Assert.AreEqual(EnterAction.None, rules[1].Action);
	}

	[TestMethod]
	[DataRow("not json", DisplayName = "TextThatIsNoJson")]
	[DataRow("[]", DisplayName = "ADocumentThatIsNoObject")]
	[DataRow("""{ "comments": [] }""", DisplayName = "CommentsThatAreNoObject")]
	[DataRow("""{ "comments": { "blockComment": ["/*"] } }""", DisplayName = "ABlockCommentOfOneDelimiter")]
	[DataRow("""{ "comments": { "blockComment": ["", "*/"] } }""", DisplayName = "ABlockCommentWithABlankDelimiter")]
	[DataRow("""{ "brackets": [ ["("] ] }""", DisplayName = "ABracketOfOneToken")]
	[DataRow("""{ "brackets": [ ["", ")"] ] }""", DisplayName = "ABracketWithAnEmptyToken")]
	[DataRow("""{ "autoClosingPairs": [ { "open": "(" } ] }""", DisplayName = "APairWithNoCloser")]
	[DataRow("""{ "autoClosingPairs": [ { "open": "(", "close": ")", "notIn": "string" } ] }""", DisplayName = "ANotInThatIsNoArray")]
	[DataRow("""{ "wordPattern": 3 }""", DisplayName = "AWordPatternThatIsNoPattern")]
	[DataRow("""{ "wordPattern": "(" }""", DisplayName = "APatternThatIsNoRegularExpression")]
	[DataRow("""{ "folding": { "offSide": "yes" } }""", DisplayName = "AnOffSideThatIsNoBoolean")]
	[DataRow("""{ "onEnterRules": [ { "action": { "indent": "none" } } ] }""", DisplayName = "ARuleWithNoBeforeText")]
	[DataRow("""{ "onEnterRules": [ { "beforeText": "x", "action": { "indent": "sideways" } } ] }""", DisplayName = "ARuleWithAnUnknownAction")]
	[DataRow("""{ "stringLiterals": ["round"] }""", DisplayName = "AnUnknownStringStyle")]
	public void AFileThatBreaksTheFormat_Throws(string json) => Assert.ThrowsExactly<FormatException>(() => LanguageConfigurationParser.Parse(json));

	[TestMethod]
	public void TheMessageOfAFormatFailure_NamesTheMember()
	{
		var exception = Assert.ThrowsExactly<FormatException>(() => LanguageConfigurationParser.Parse("""{ "indentationRules": { "increaseIndentPattern": "(" } }"""));
		StringAssert.Contains(exception.Message, "indentationRules.increaseIndentPattern");
	}

	[TestMethod]
	public void ANullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => LanguageConfigurationParser.Parse(null!));

	[TestMethod]
	public void EveryPatternOfAFile_HasAMatchTimeout()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse("""{ "wordPattern": "\\w+", "indentationRules": { "increaseIndentPattern": "x" } }""");

		Assert.AreNotEqual(Regex.InfiniteMatchTimeout, configuration.WordPattern!.MatchTimeout);
		Assert.AreNotEqual(Regex.InfiniteMatchTimeout, configuration.IndentationRules!.IncreaseIndentPattern!.MatchTimeout);
	}
}
