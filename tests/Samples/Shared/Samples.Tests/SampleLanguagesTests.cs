using System.IO;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the languages that the files of the sample describe: Lua comes from a grammar and a language configuration, and a folder adds another.</summary>
[TestClass]
public sealed class SampleLanguagesTests
{
	[TestMethod]
	[DataRow("sample.lua", DisplayName = "TheExtensionOfLua")]
	[DataRow("lib/util.LUA", DisplayName = "TheExtensionIgnoresCase")]
	public void ALuaFile_IsAKindOfLuaByTheManifestOfTheLanguage(string path) => Assert.AreEqual(SampleDocumentKind.Lua, SampleFiles.KindOf(path));

	[TestMethod]
	public void TheCommentSyntaxOfLua_ComesFromItsLanguageConfiguration()
	{
		CommentSyntax comments = SampleEditingFeatures.CodeSyntaxOf(SampleDocumentKind.Lua)!.Value;

		Assert.AreEqual("--", comments.LineCommentDelimiter);
		Assert.AreEqual(new BlockCommentSyntax("--[[", "]]"), comments.BlockComments);
		Assert.AreEqual(StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted | StringLiteralStyles.LongBracketQuoted, comments.StringStyle);
	}

	[TestMethod]
	public void TheGrammarOfLua_TokenizesFromItsFile()
	{
		var grammar = SampleLanguages.Shared.GrammarOf(SampleLanguages.LuaId)!;

		Assert.IsTrue(grammar.TokenizeLine("local x = 1 -- note").Tokens.Any(token => token.Scopes.Contains("keyword.local.lua")));
		Assert.IsTrue(grammar.TokenizeLine("-- note").Tokens.Any(token => token.Scopes.Contains("comment.line.double-dash.lua")));
		Assert.AreSame(grammar, SampleLanguages.Shared.GrammarOf(SampleLanguages.LuaId));
	}

	[TestMethod]
	public void TheIndentationOfLua_FollowsItsIndentationRules()
	{
		IIndentationPolicy policy = SampleLanguages.Shared.ConfigurationOf(SampleDocumentKind.Lua)!.CreateIndentationPolicy();

		Assert.AreEqual(EnterActionKind.Indent, policy.GetEnterAction(new IndentationRequest("if x then", "", "    ", UseSmartIndent: true)).Kind);
		Assert.AreEqual(EnterActionKind.Indent, policy.GetEnterAction(new IndentationRequest("local function f(a)", "", "    ", UseSmartIndent: true)).Kind);
		Assert.AreEqual(EnterActionKind.Outdent, policy.GetEnterAction(new IndentationRequest("x = 1", "end", "    ", UseSmartIndent: true)).Kind);
		Assert.AreEqual(EnterActionKind.IndentOutdent, policy.GetEnterAction(new IndentationRequest("if x then", "end", "    ", UseSmartIndent: true)).Kind);
		Assert.AreEqual(EnterActionKind.IndentOutdent, policy.GetEnterAction(new IndentationRequest("--[[", "]]", "    ", UseSmartIndent: true)).Kind);
		Assert.AreEqual(EnterActionKind.None, policy.GetEnterAction(new IndentationRequest("x = 1", "y = 2", "    ", UseSmartIndent: true)).Kind);
	}

	[TestMethod]
	public void TheAutoClosingPairsOfLua_KeepQuotesOutOfStringsAndComments()
	{
		AutoClosingOptions options = SampleLanguages.Shared.ConfigurationOf(SampleDocumentKind.Lua)!.CreateAutoClosingOptions();

		CollectionAssert.AreEqual(new[] { "{", "[", "(", "\"", "'" }, options.Pairs.Select(pair => pair.Open).ToArray());
		Assert.IsTrue(options.Pairs.Where(pair => pair.Kind == AutoClosingPairKind.Quote).All(pair => pair.NotIn == (AutoClosingScopeKinds.StringLiteral | AutoClosingScopeKinds.Comment)));
	}

	[TestMethod]
	public void TheFoldingMarkersAndTheWordPatternOfLua_ComeFromItsLanguageConfiguration()
	{
		var configuration = SampleLanguages.Shared.ConfigurationOf(SampleDocumentKind.Lua)!;

		Assert.IsTrue(configuration.Folding!.MarkerStart!.IsMatch("-- #region helpers"));
		Assert.IsTrue(configuration.Folding.MarkerEnd!.IsMatch("--endregion"));
		Assert.AreEqual("util", configuration.WordPattern!.Match("util.shout").Value);
	}

	[TestMethod]
	public void ALanguageThatIsNotLua_HasNoConfigurationFile()
	{
		Assert.IsNull(SampleLanguages.Shared.ConfigurationOf(SampleDocumentKind.CSharp));
		Assert.IsNull(SampleLanguages.Shared.ConfigurationOf("no-such-language"));
		Assert.IsNull(SampleLanguages.Shared.GrammarOf("no-such-language"));
	}

	[TestMethod]
	public void AFolderOfFiles_AddsALanguageWithNoCode()
	{
		using var directory = new TemporaryDirectory("languages-");
		string ini = Path.Combine(directory.Path, "ini");
		Directory.CreateDirectory(ini);

		File.WriteAllText(
			Path.Combine(ini, "package.json"),
			"""{ "contributes": { "languages": [ { "id": "ini", "extensions": [".ini"], "configuration": "./language-configuration.json" } ] } }"""
		);

		File.WriteAllText(Path.Combine(ini, "language-configuration.json"), """{ "comments": { "lineComment": ";" } }""");

		SampleLanguages languages = SampleLanguages.Load(directory.Path);

		Assert.AreEqual("ini", languages.FindByPath(@"C:\data\settings.ini")?.Id);
		Assert.AreEqual(";", languages.ConfigurationOf("ini")!.Comments.LineCommentDelimiter);
		Assert.IsNull(languages.FindByPath("sample.lua"));
	}

	[TestMethod]
	public void AMissingFolder_HoldsNoLanguage() => Assert.IsNull(SampleLanguages.Load(Path.Combine(Path.GetTempPath(), "no-such-languages-folder")).FindByPath("sample.lua"));

	[TestMethod]
	public void AMalformedConfiguration_ThrowsWhenTheLanguageIsUsed()
	{
		using var directory = new TemporaryDirectory("languages-");
		string broken = Path.Combine(directory.Path, "broken");
		Directory.CreateDirectory(broken);

		File.WriteAllText(Path.Combine(broken, "package.json"), """{ "languages": [ { "id": "broken", "extensions": [".brk"], "configuration": "./c.json" } ] }""");
		File.WriteAllText(Path.Combine(broken, "c.json"), """{ "comments": [] }""");

		SampleLanguages languages = SampleLanguages.Load(directory.Path);

		Assert.AreEqual("broken", languages.FindByPath("a.brk")?.Id);
		Assert.ThrowsExactly<FormatException>(() => languages.ConfigurationOf("broken"));
	}
}
