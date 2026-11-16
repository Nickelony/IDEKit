using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class SnippetExpanderVariableTests
{
	private static string? Resolve(string name)
	{
		return name switch
		{
			"TM_FILENAME" => "level_one.lua",
			"EMPTY" => string.Empty,
			"WORD" => "hello world",
			"YEAR" => "2026",
			_ => null,
		};
	}

	private static SnippetExpansion Expand(string snippet) => SnippetExpander.WithVariables(Resolve).Expand(snippet);

	[TestMethod]
	public void Expand_ASimpleVariable_IsReplacedByItsValue()
	{
		SnippetExpansion result = Expand("-- $TM_FILENAME!");

		Assert.AreEqual("-- level_one.lua!", result.Text);
		Assert.IsEmpty(result.Placeholders);
	}

	[TestMethod]
	public void Expand_ABracedVariable_IsReplacedByItsValue() => Assert.AreEqual("level_one.luaX", Expand("${TM_FILENAME}X").Text);

	[TestMethod]
	public void Expand_AnUnknownVariableWithoutADefault_KeepsItsLiteralText() =>
		Assert.AreEqual("$MISSING and ${MISSING}", Expand("$MISSING and ${MISSING}").Text);

	[TestMethod]
	public void Expand_AnEmptyValueWithoutADefault_InsertsNothing() => Assert.AreEqual("[]", Expand("[$EMPTY]").Text);

	[TestMethod]
	public void Expand_ADefault_IsUsedForAnUnknownOrEmptyVariableAndMayHoldPlaceholders()
	{
		SnippetExpansion result = Expand("${MISSING:fallback ${1:name}}|${EMPTY:other}|${TM_FILENAME:unused}");

		Assert.AreEqual("fallback name|other|level_one.lua", result.Text);
		Assert.HasCount(1, result.Placeholders);
		Assert.AreEqual(1, result.Placeholders[0].Index);
	}

	[TestMethod]
	public void Expand_ATabstopAndAVariableTogether_KeepTheTabstopModel()
	{
		SnippetExpansion result = Expand("local ${1:$TM_FILENAME} = $0");

		Assert.AreEqual("local level_one.lua = ", result.Text);
		Assert.AreSequenceEqual([1, 0], [.. result.Placeholders.Select(placeholder => placeholder.Index)]);
	}

	[TestMethod]
	[DataRow(@"${TM_FILENAME/(.*)\.lua/$1/}", "level_one")]
	[DataRow(@"${TM_FILENAME/\.lua$//}", "level_one")]
	[DataRow(@"${WORD/o/0/}", "hell0 world")]
	[DataRow(@"${WORD/o/0/g}", "hell0 w0rld")]
	[DataRow(@"${WORD/HELLO/x/i}", "x world")]
	[DataRow(@"${WORD/(\w+) (\w+)/${2:/upcase} ${1:/capitalize}/}", "WORLD Hello")]
	[DataRow(@"${TM_FILENAME/(.*)_(.*)\.lua/${1:/pascalcase}${2:/pascalcase}/}", "LevelOne")]
	[DataRow(@"${TM_FILENAME/(.*)_(.*)\.lua/${1:/camelcase}${2:/pascalcase}/}", "levelOne")]
	[DataRow(@"${WORD/(hello)|(nothing)/${2:-none}/}", "none world")]
	[DataRow(@"${WORD/(hello)|(nothing)/${1:+yes}${2:+no}/}", "yes world")]
	[DataRow(@"${WORD/(x)?hello/${1:?with:without}/}", "without world")]
	[DataRow(@"${WORD/(x)?hello/${1:fallback}/}", "fallback world")]
	[DataRow(@"${WORD/hello/a\/b/}", "a/b world")]
	[DataRow(@"${WORD/hello/\$1/}", "$1 world")]
	[DataRow(@"${YEAR/\d{2}(\d{2})/$1/}", "26")]
	[DataRow(@"${TM_FILENAME/[^}]+/X/}", "X")]
	[DataRow(@"${WORD/(\w+)\s{1}(\w+)/${2:/upcase}/}", "WORLD")]
	[DataRow(@"${WORD/o/0/g}!", "hell0 w0rld!")]
	public void Expand_ATransform_RewritesTheValue(string snippet, string expected)
	{
		SnippetExpansion result = Expand(snippet);

		Assert.AreEqual(expected, result.Text);
		Assert.IsEmpty(result.Placeholders);
	}

	[TestMethod]
	public void Expand_ATransformInsideADefault_RewritesTheValueAndKeepsTheTabstop()
	{
		SnippetExpansion result = Expand(@"${1:${YEAR/\d{2}(\d{2})/$1/}}|$0");

		Assert.AreEqual("26|", result.Text);
		Assert.AreSequenceEqual([1, 0], [.. result.Placeholders.Select(placeholder => placeholder.Index)]);
		Assert.AreEqual(2, result.Placeholders[0].Range.Length);
	}

	[TestMethod]
	[DataRow(@"${MISSING/(a)/$1/}")]
	[DataRow(@"${WORD/(/$1/}")]
	[DataRow(@"${MISSING/(h)/\}${1:/upcase}/}")]
	[DataRow(@"${1/(.*)/$1/}")]
	[DataRow(@"${1/(.*)/${1:/upcase}/}")]
	[DataRow(@"${WORD/(h)/$1}")]
	public void Expand_ATransformThatDoesNotApply_KeepsItsSourceTextAndAddsNoTabstop(string snippet)
	{
		SnippetExpansion result = Expand(snippet);

		Assert.AreEqual(snippet, result.Text);
		Assert.IsEmpty(result.Placeholders);
	}

	[TestMethod]
	public void Expand_AMirroredTabstopTransform_KeepsOneTabstopAndTheTransformText()
	{
		SnippetExpansion result = Expand("$1 ${1/(.*)/${1:/upcase}/}");

		Assert.AreEqual(" ${1/(.*)/${1:/upcase}/}", result.Text);
		Assert.HasCount(1, result.Placeholders);
		Assert.AreEqual(1, result.Placeholders[0].Index);
		Assert.AreEqual(0, result.Placeholders[0].Range.Offset);
	}

	[TestMethod]
	public void Expand_ATransformWithoutAResolver_KeepsItsSourceTextAndAddsNoTabstop()
	{
		const string snippet = @"${TM_FILENAME/(.*)\..+$/${1:/upcase}$1/}";

		SnippetExpansion result = SnippetExpander.Default.Expand(snippet);

		Assert.AreEqual(snippet, result.Text);
		Assert.IsEmpty(result.Placeholders);
	}

	[TestMethod]
	public void Expand_ATransformThatBacktracksCatastrophicallyWithAGroupReference_KeepsItsSourceTextAndAddsNoTabstop()
	{
		static string? Pathological(string name) => new string('a', 40) + "!";

		SnippetExpansion result = SnippetExpander.WithVariables(Pathological).Expand("${V/(a+)+$/$1/}");

		Assert.AreEqual("${V/(a+)+$/$1/}", result.Text);
		Assert.IsEmpty(result.Placeholders);
	}

	[TestMethod]
	public void Expand_ATransformOnAnUnknownVariable_KeepsItsLiteralText() => Assert.AreEqual("${MISSING/a/b/}", Expand("${MISSING/a/b/}").Text);

	[TestMethod]
	public void Expand_ATransformWhoseRegularExpressionDoesNotCompile_KeepsItsLiteralText() =>
		Assert.AreEqual("${WORD/(/x/}", Expand("${WORD/(/x/}").Text);

	[TestMethod]
	public void Expand_ATransformOnATabstop_KeepsItsLiteralText() => Assert.AreEqual("${1/a/b/}", Expand("${1/a/b/}").Text);

	[TestMethod]
	public void Expand_AnEscapedDollarBeforeAName_IsNotAVariable() => Assert.AreEqual("$TM_FILENAME", Expand(@"\$TM_FILENAME").Text);

	[TestMethod]
	public void Expand_ASnippetWithoutVariables_ExpandsAsWithoutTheResolver()
	{
		const string snippet = "for ${1:i} = 1, ${2|3,4|} do\n\t$0\nend";

		SnippetExpansion plain = SnippetExpander.Default.Expand(snippet);
		SnippetExpansion withVariables = Expand(snippet);

		Assert.AreEqual(plain.Text, withVariables.Text);
		Assert.AreEqual(plain.Placeholders.Count, withVariables.Placeholders.Count);
	}

	[TestMethod]
	public void Expand_WithoutTheResolver_KeepsAVariableLiteral() =>
		Assert.AreEqual("$TM_FILENAME ${TM_FILENAME/a/b/}", SnippetExpander.Default.Expand("$TM_FILENAME ${TM_FILENAME/a/b/}").Text);

	[TestMethod]
	public void Expand_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => SnippetExpander.WithVariables(Resolve).Expand(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => SnippetExpander.WithVariables(null!));
	}

	[TestMethod]
	public void WithVariables_TheExpanderCanReplaceTheDefaultOnTheCommitPath()
	{
		var item = new CompletionItem("header")
		{
			InsertText = "-- ${TM_FILENAME}: ${1:note}",
			InsertTextFormat = CompletionInsertTextFormat.Snippet,
		};

		CompletionInsertion insertion = CompletionInsertionResolver.Resolve(item, SnippetExpander.WithVariables(Resolve));

		Assert.AreEqual("-- level_one.lua: note", insertion.Text);
		Assert.AreSequenceEqual([1], [.. insertion.Placeholders!.Select(placeholder => placeholder.Index)]);
	}

	[TestMethod]
	public void Default_ResolvesNoVariable() => Assert.AreEqual("${TM_FILENAME}", SnippetExpander.Default.Expand("${TM_FILENAME}").Text);

	[TestMethod]
	public void Expand_ATransformThatBacktracksCatastrophically_IsNotApplied()
	{
		static string? Pathological(string name) => new string('a', 40) + "!";

		SnippetExpansion result = SnippetExpander.WithVariables(Pathological).Expand("${V/(a+)+$/x/}");

		Assert.AreEqual("${V/(a+)+$/x/}", result.Text);
	}
}
