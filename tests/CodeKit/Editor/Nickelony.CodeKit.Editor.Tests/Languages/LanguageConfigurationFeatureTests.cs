using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the indentation policy and the auto-closing options that a language configuration creates.
/// </summary>
[TestClass]
public sealed class LanguageConfigurationFeatureTests
{
	private const string Lua = """
		{
			"comments": { "lineComment": "--", "blockComment": ["--[[", "]]"] },
			"autoClosingPairs": [
				["(", ")"],
				{ "open": "\"", "close": "\"", "notIn": ["string", "comment"] }
			],
			"indentationRules": {
				"increaseIndentPattern": "^((?!(\\-\\-)).)*((\\b(else|function|then|do|repeat)\\b((?!\\b(end|until)\\b).)*)|(\\{\\s*))$",
				"decreaseIndentPattern": "^\\s*((\\b(elseif|else|end|until)\\b)|(\\})|(\\)))",
				"indentNextLinePattern": "^\\s*if\\b.*\\)\\s*$",
				"unIndentedLinePattern": "^\\s*--\\[\\["
			}
		}
		""";

	private static EnterAction Enter(IIndentationPolicy policy, string previous, string current = "", bool smart = true)
	{
		return policy.GetEnterAction(
			new IndentationRequest(PreviousLineText: previous, CurrentLineText: current, IndentationUnit: "    ", UseSmartIndent: smart)
		);
	}

	[TestMethod]
	[DataRow("local function f()", "", EnterActionKind.Indent, DisplayName = "ABlockOpenerIndentsTheNewLine")]
	[DataRow("if x then", "", EnterActionKind.Indent, DisplayName = "AThenIndentsTheNewLine")]
	[DataRow("x = 1", "end", EnterActionKind.Outdent, DisplayName = "ACloserOutdentsTheNewLine")]
	[DataRow("x = 1", "  else", EnterActionKind.Outdent, DisplayName = "AnElseOutdentsTheNewLine")]
	[DataRow("if x then", "end", EnterActionKind.IndentOutdent, DisplayName = "ABreakBetweenAnOpenerAndACloserSplitsThem")]
	[DataRow("x = 1", "y = 2", EnterActionKind.None, DisplayName = "APlainLineKeepsTheIndentation")]
	[DataRow("-- if x then", "", EnterActionKind.None, DisplayName = "ACommentedOpenerOpensNothing")]
	[DataRow("if (x)", "", EnterActionKind.Indent, DisplayName = "ALineThatIndentsTheNextLineIndentsIt")]
	[DataRow("x = 1", "--[[ text", EnterActionKind.LeaveUnchanged, DisplayName = "AnUnindentedLineIsKept")]
	public void TheIndentationRules_ChooseTheActionOfALine(string previous, string current, EnterActionKind expected) =>
		Assert.AreEqual(expected, Enter(LanguageConfigurationParser.Parse(Lua).CreateIndentationPolicy(), previous, current).Kind);

	[TestMethod]
	public void WithSmartIndentOff_TheRulesDoNotApply()
	{
		Assert.AreEqual(
			EnterAction.None,
			Enter(LanguageConfigurationParser.Parse(Lua).CreateIndentationPolicy(), "local function f()", smart: false)
		);
	}

	[TestMethod]
	public void AConfigurationWithNoRules_KeepsTheIndentation() =>
		Assert.AreEqual(EnterAction.None, Enter(LanguageConfiguration.Default.CreateIndentationPolicy(), "if x then", "end"));

	[TestMethod]
	public void AnOnEnterRule_DecidesBeforeTheIndentationRules()
	{
		const string json = """
			{
				"indentationRules": { "increaseIndentPattern": "then$" },
				"onEnterRules": [ { "beforeText": "^\\s*--", "action": { "indent": "none", "appendText": "-- " } } ]
			}
			""";

		IIndentationPolicy policy = LanguageConfigurationParser.Parse(json).CreateIndentationPolicy();

		Assert.AreEqual(EnterAction.None with { AppendText = "-- " }, Enter(policy, "-- if x then"));
		Assert.AreEqual(EnterActionKind.Indent, Enter(policy, "if x then").Kind);
	}

	[TestMethod]
	public void AnOnEnterRule_ReadsTheTextAfterTheCaret()
	{
		const string json = """{ "onEnterRules": [ { "beforeText": "\\{$", "afterText": "^\\s*\\}", "action": { "indent": "indentOutdent" } } ] }""";

		IIndentationPolicy policy = LanguageConfigurationParser.Parse(json).CreateIndentationPolicy();

		Assert.AreEqual(EnterActionKind.IndentOutdent, Enter(policy, "{", "}").Kind);
		Assert.AreEqual(EnterActionKind.None, Enter(policy, "{", "x").Kind);
	}

	[TestMethod]
	public void AnOnEnterRuleOfThePreviousLine_NeedsTheSnapshot()
	{
		const string json = """{ "onEnterRules": [ { "beforeText": "^\\s*b$", "previousLineText": "^a$", "action": { "indent": "indent" } } ] }""";

		IIndentationPolicy policy = LanguageConfigurationParser.Parse(json).CreateIndentationPolicy();

		var withSnapshot = new IndentationRequest(PreviousLineText: "b", CurrentLineText: "", IndentationUnit: "    ", UseSmartIndent: true)
		{
			Snapshot = new StringTextSnapshot("a\nb"),
			PreviousLineOffset = 2,
		};

		var otherAbove = new IndentationRequest(PreviousLineText: "b", CurrentLineText: "", IndentationUnit: "    ", UseSmartIndent: true)
		{
			Snapshot = new StringTextSnapshot("c\nb"),
			PreviousLineOffset = 2,
		};

		Assert.AreEqual(EnterActionKind.Indent, policy.GetEnterAction(withSnapshot).Kind);
		Assert.AreEqual(EnterActionKind.None, policy.GetEnterAction(otherAbove).Kind);
		Assert.AreEqual(EnterActionKind.None, Enter(policy, "b").Kind);
	}

	[TestMethod]
	public void ARuleOfThePreviousLine_FindsNothingAboveTheFirstLine()
	{
		const string json = """{ "onEnterRules": [ { "beforeText": "^b$", "previousLineText": ".*", "action": { "indent": "indent" } } ] }""";

		IIndentationPolicy policy = LanguageConfigurationParser.Parse(json).CreateIndentationPolicy();

		var request = new IndentationRequest(PreviousLineText: "b", CurrentLineText: "", IndentationUnit: "    ", UseSmartIndent: true)
		{
			Snapshot = new StringTextSnapshot("b"),
			PreviousLineOffset = 0,
		};

		Assert.AreEqual(EnterActionKind.None, policy.GetEnterAction(request).Kind);
	}

	[TestMethod]
	public void APatternThatRunsPastItsTimeout_DoesNotMatch()
	{
		const string json = """{ "indentationRules": { "increaseIndentPattern": "^(a+)+$" } }""";

		IIndentationPolicy policy = LanguageConfigurationParser.Parse(json).CreateIndentationPolicy();

		Assert.AreEqual(EnterActionKind.None, Enter(policy, new string('a', 60) + "!").Kind);
	}

	[TestMethod]
	public void ALineThatIsNull_MatchesNoPattern()
	{
		IIndentationPolicy policy = LanguageConfigurationParser.Parse(Lua).CreateIndentationPolicy();

		Assert.AreEqual(
			EnterActionKind.None,

			policy
				.GetEnterAction(
					new IndentationRequest(PreviousLineText: null!, CurrentLineText: null!, IndentationUnit: "    ", UseSmartIndent: true)
				)
				.Kind
		);
	}

	[TestMethod]
	public void TheAutoClosingOptions_CarryThePairsAndTheScopeOfTheCommentSyntax()
	{
		LanguageConfiguration configuration = LanguageConfigurationParser.Parse(Lua) with { AutoCloseBefore = ";" };
		AutoClosingOptions options = configuration.CreateAutoClosingOptions();

		Assert.AreSequenceEqual([.. configuration.AutoClosingPairs], [.. options.Pairs]);
		Assert.AreEqual(";", options.AutoCloseBefore);

		var snapshot = new StringTextSnapshot("x = \"a\" -- note");

		Assert.AreEqual(AutoClosingScopeKinds.None, options.GetScopeAt!(snapshot, 1));
		Assert.AreEqual(AutoClosingScopeKinds.StringLiteral, options.GetScopeAt(snapshot, 6));
		Assert.AreEqual(AutoClosingScopeKinds.Comment, options.GetScopeAt(snapshot, 12));
	}

	[TestMethod]
	public void TheScopeOfTheOptions_FollowsTheSnapshotItIsAskedAbout()
	{
		AutoClosingOptions options = LanguageConfigurationParser.Parse(Lua).CreateAutoClosingOptions();

		Assert.AreEqual(AutoClosingScopeKinds.Comment, options.GetScopeAt!(new StringTextSnapshot("-- a"), 3));
		Assert.AreEqual(AutoClosingScopeKinds.None, options.GetScopeAt(new StringTextSnapshot("x -- a"), 1));
	}

	[TestMethod]
	public void AConfigurationWithNoComments_NeedsNoScope()
	{
		AutoClosingOptions options = LanguageConfiguration.Default.CreateAutoClosingOptions();

		Assert.IsNull(options.GetScopeAt);
		Assert.IsEmpty(options.Pairs);
	}

	[TestMethod]
	public void ATypedQuote_ClosesInCodeAndNotInAComment()
	{
		AutoClosingOptions options = LanguageConfigurationParser.Parse(Lua).CreateAutoClosingOptions();

		bool inCode = Plan(options, "x = ");
		bool inComment = Plan(options, "-- note ");

		Assert.IsTrue(inCode);
		Assert.IsFalse(inComment);
	}

	private static bool Plan(AutoClosingOptions options, string text)
	{
		var snapshot = new StringTextSnapshot(text);

		var request = new AutoClosingRequest(
			snapshot,
			CaretOffset: snapshot.TextLength,
			InputText: "\"",
			options,
			GetScopeAt: offset => options.GetScopeAt!(snapshot, offset)
		);

		return AutoClosingPlanner.TryPlanAction(request, out _);
	}

	[TestMethod]
	public void TheListsOfAConfiguration_AreCopied()
	{
		var pairs = new List<AutoClosingPair> { AutoClosingPair.Parentheses };
		LanguageConfiguration configuration = new() { AutoClosingPairs = pairs };

		pairs.Clear();

		Assert.HasCount(1, configuration.AutoClosingPairs);
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageConfiguration { Brackets = null! });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new LanguageConfiguration { AutoClosingPairs = [null!] });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new LanguageConfiguration { OnEnterRules = [null!] });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new LanguageConfiguration { Brackets = [new BracketPair('"', '"')] });
	}
}
