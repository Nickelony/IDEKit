using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies that the manifest of a Visual Studio Code extension becomes language definitions with absolute paths.
/// </summary>
[TestClass]
public sealed class LanguageManifestParserTests
{
	// The manifest that the Lua extension of Visual Studio Code ships, without its unrelated members.
	private const string VsCodeLua = """
		{
			"name": "lua",
			"contributes": {
				"languages": [
					{
						"id": "lua",
						"extensions": [ ".lua" ],
						"aliases": [ "Lua", "lua" ],
						"configuration": "./language-configuration.json"
					}
				],
				"grammars": [
					{
						"language": "lua",
						"scopeName": "source.lua",
						"path": "./syntaxes/lua.tmLanguage.json",
						"tokenTypes": { "comment.line.double-dash.doc.lua": "other" }
					}
				]
			}
		}
		""";

	private static readonly string s_folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "language-manifest-tests"));

	[TestMethod]
	public void TheManifestOfAnExtension_JoinsTheLanguageAndItsGrammar()
	{
		LanguageDefinition lua = LanguageManifestParser.Parse(VsCodeLua, s_folder).Single();

		Assert.AreEqual("lua", lua.Id);
		Assert.AreSequenceEqual([".lua"], [.. lua.Extensions]);

		Assert.AreEqual("source.lua", lua.GrammarScopeName);
		Assert.AreEqual(Path.Combine(s_folder, "language-configuration.json"), lua.ConfigurationPath);
		Assert.AreEqual(Path.Combine(s_folder, "syntaxes", "lua.tmLanguage.json"), lua.GrammarPath);
	}

	[TestMethod]
	public void AnObjectWithTheArraysAtItsRoot_IsReadToo()
	{
		const string json = """{ "languages": [ { "id": "ini", "extensions": [".ini"], "filenames": ["Settings"] } ] }""";

		LanguageDefinition ini = LanguageManifestParser.Parse(json, s_folder).Single();

		Assert.AreSequenceEqual(["Settings"], [.. ini.FileNames]);

		Assert.IsNull(ini.GrammarPath);
		Assert.IsNull(ini.GrammarScopeName);
		Assert.IsNull(ini.ConfigurationPath);
	}

	[TestMethod]
	public void TheFirstLine_IsCompiledWithATimeout()
	{
		const string json = """{ "languages": [ { "id": "lua", "firstLine": "^#!.*\\blua\\b" } ] }""";

		LanguageDefinition lua = LanguageManifestParser.Parse(json, s_folder).Single();

		Assert.IsTrue(lua.FirstLinePattern!.IsMatch("#!/usr/bin/env lua"));
		Assert.AreNotEqual(System.Text.RegularExpressions.Regex.InfiniteMatchTimeout, lua.FirstLinePattern.MatchTimeout);
	}

	[TestMethod]
	public void AGrammarOfNoLanguage_BelongsToNoDefinition()
	{
		const string json = """
			{
				"languages": [ { "id": "a" } ],
				"grammars": [ { "scopeName": "injection.x", "path": "./x.json" }, { "language": "b", "scopeName": "source.b", "path": "./b.json" } ]
			}
			""";

		LanguageDefinition a = LanguageManifestParser.Parse(json, s_folder).Single();

		Assert.IsNull(a.GrammarPath);
	}

	[TestMethod]
	public void SeveralLanguages_KeepTheOrderOfTheManifest()
	{
		const string json = """{ "languages": [ { "id": "b" }, { "id": "a" }, { "id": "c" } ] }""";
		Assert.AreSequenceEqual(["b", "a", "c"], [.. LanguageManifestParser.Parse(json, s_folder).Select(language => language.Id)]);
	}

	[TestMethod]
	public void AGrammarJoinsTheLanguageWithoutRegardToCase()
	{
		const string json = """
			{
				"languages": [ { "id": "Lua" } ],
				"grammars": [ { "language": "lua", "scopeName": "source.lua", "path": "lua.json" } ]
			}
			""";

		Assert.AreEqual("source.lua", LanguageManifestParser.Parse(json, s_folder).Single().GrammarScopeName);
	}

	[TestMethod]
	public void AManifestWithNoLanguages_GivesNone()
	{
		Assert.IsEmpty(LanguageManifestParser.Parse("{}", s_folder));
		Assert.IsEmpty(LanguageManifestParser.Parse("""{ "contributes": { "themes": [] } }""", s_folder));
	}

	[TestMethod]
	[DataRow("not json", DisplayName = "TextThatIsNoJson")]
	[DataRow("[]", DisplayName = "ADocumentThatIsNoObject")]
	[DataRow("""{ "languages": {} }""", DisplayName = "LanguagesThatAreNoArray")]
	[DataRow("""{ "languages": [ 1 ] }""", DisplayName = "ALanguageThatIsNoObject")]
	[DataRow("""{ "languages": [ { "extensions": [".x"] } ] }""", DisplayName = "ALanguageWithNoId")]
	[DataRow("""{ "languages": [ { "id": "x", "extensions": "x" } ] }""", DisplayName = "ExtensionsThatAreNoArray")]
	[DataRow("""{ "languages": [ { "id": "x", "extensions": [1] } ] }""", DisplayName = "AnExtensionThatIsNoString")]
	[DataRow("""{ "languages": [ { "id": "x", "configuration": 3 } ] }""", DisplayName = "AConfigurationThatIsNoString")]
	[DataRow("""{ "languages": [ { "id": "x", "firstLine": "(" } ] }""", DisplayName = "AFirstLineThatIsNoRegularExpression")]
	[DataRow("""{ "grammars": [ 1 ] }""", DisplayName = "AGrammarThatIsNoObject")]
	public void AManifestThatBreaksTheFormat_Throws(string json) =>
		Assert.ThrowsExactly<FormatException>(() => LanguageManifestParser.Parse(json, s_folder));

	[TestMethod]
	public void Read_AManifestThatTheFormatAccepts_ReturnsTheDefinitions()
	{
		LanguageManifestReadResult result = LanguageManifestParser.Read(VsCodeLua, s_folder);

		Assert.IsTrue(result.Succeeded);
		Assert.IsNull(result.Issue);
		Assert.AreEqual("lua", result.Definitions.Single().Id);
	}

	[TestMethod]
	public void Read_AManifestWithNoLanguages_SucceedsWithNone()
	{
		LanguageManifestReadResult result = LanguageManifestParser.Read("{}", s_folder);

		Assert.IsTrue(result.Succeeded);
		Assert.IsEmpty(result.Definitions);
	}

	[TestMethod]
	[DataRow("not json", "(document)", true, DisplayName = "TextThatIsNoJson")]
	[DataRow("[]", "(document)", false, DisplayName = "ADocumentThatIsNoObject")]
	[DataRow("""{ "languages": {} }""", "languages", false, DisplayName = "LanguagesThatAreNoArray")]
	[DataRow("""{ "languages": [ { "extensions": [".x"] } ] }""", "languages[0]", false, DisplayName = "ALanguageWithNoId")]
	[DataRow("""{ "languages": [ { "id": "x", "extensions": [1] } ] }""", "languages[0].extensions[0]", false, DisplayName = "AnExtensionThatIsNoString")]
	[DataRow("""{ "languages": [ { "id": "x", "firstLine": "(" } ] }""", "languages[0].firstLine", true, DisplayName = "AFirstLineThatIsNoRegularExpression")]
	public void Read_AManifestThatBreaksTheFormat_ReturnsTheIssueThatNamesTheMember(string json, string member, bool hasException)
	{
		LanguageManifestReadResult result = LanguageManifestParser.Read(json, s_folder);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Definitions);
		Assert.AreEqual(member, result.Issue.Member);
		Assert.Contains(member == "(document)" ? "manifest" : member, result.Issue.Message);
		Assert.AreEqual(hasException, result.Issue.Exception is not null);
	}

	[TestMethod]
	public void Parse_AManifestThatBreaksTheFormat_ThrowsTheMessageAndTheExceptionOfTheIssue()
	{
		LanguageReadIssue issue = LanguageManifestParser.Read("not json", s_folder).Issue!;

		FormatException exception = Assert.ThrowsExactly<FormatException>(() => LanguageManifestParser.Parse("not json", s_folder));

		Assert.AreEqual(issue.Message, exception.Message);
		Assert.AreEqual(issue.Exception?.GetType(), exception.InnerException?.GetType());
		Assert.AreEqual(issue.Exception?.Message, exception.InnerException?.Message);
	}

	[TestMethod]
	[DataRow("""{ "languages": [ { "id": "x", "configuration": "./a\u0000.json" } ] }""", "languages[0].configuration", DisplayName = "AConfigurationWithANullCharacter")]
	[DataRow(
		"""{ "languages": [ { "id": "x" } ], "grammars": [ { "language": "x", "scopeName": "s", "path": "./a\u0000.json" } ] }""",
		"grammars[0].path",
		DisplayName = "AGrammarPathWithANullCharacter"
	)]
	public void Read_APathWithANullCharacter_ReturnsTheIssueThatNamesTheMember(string json, string member)
	{
		LanguageManifestReadResult result = LanguageManifestParser.Read(json, s_folder);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(member, result.Issue.Member);
		Assert.Contains(member, result.Issue.Message);
		Assert.IsInstanceOfType<ArgumentException>(result.Issue.Exception);
	}

	[TestMethod]
	public void Parse_APathWithANullCharacter_ThrowsFormatExceptionWithTheCaughtException()
	{
		const string Json = """{ "languages": [ { "id": "x", "configuration": "./a\u0000.json" } ] }""";

		FormatException exception = Assert.ThrowsExactly<FormatException>(() => LanguageManifestParser.Parse(Json, s_folder));

		Assert.Contains("languages[0].configuration", exception.Message);
		Assert.IsInstanceOfType<ArgumentException>(exception.InnerException);
	}

	[TestMethod]
	public void Read_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageManifestParser.Read(null!, s_folder));
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageManifestParser.Read("{}", null!));
	}

	[TestMethod]
	public void ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageManifestParser.Parse(null!, s_folder));
		Assert.ThrowsExactly<ArgumentNullException>(() => LanguageManifestParser.Parse("{}", null!));
	}

	[TestMethod]
	public void TheDefinitions_FeedACatalogThatFindsTheFile()
	{
		var catalog = new LanguageCatalog(LanguageManifestParser.Parse(VsCodeLua, s_folder));
		Assert.AreEqual("lua", catalog.FindByPath("sample.lua")?.Id);
	}
}
