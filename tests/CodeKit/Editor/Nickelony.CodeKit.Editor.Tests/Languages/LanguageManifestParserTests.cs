using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies that the manifest of a Visual Studio Code extension becomes language definitions with absolute paths.</summary>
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
		CollectionAssert.AreEqual(new[] { ".lua" }, lua.Extensions.ToArray());

		Assert.AreEqual("source.lua", lua.GrammarScopeName);
		Assert.AreEqual(Path.Combine(s_folder, "language-configuration.json"), lua.ConfigurationPath);
		Assert.AreEqual(Path.Combine(s_folder, "syntaxes", "lua.tmLanguage.json"), lua.GrammarPath);
	}

	[TestMethod]
	public void AnObjectWithTheArraysAtItsRoot_IsReadToo()
	{
		const string json = """{ "languages": [ { "id": "ini", "extensions": [".ini"], "filenames": ["Settings"] } ] }""";

		LanguageDefinition ini = LanguageManifestParser.Parse(json, s_folder).Single();

		CollectionAssert.AreEqual(new[] { "Settings" }, ini.FileNames.ToArray());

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
		CollectionAssert.AreEqual(new[] { "b", "a", "c" }, LanguageManifestParser.Parse(json, s_folder).Select(language => language.Id).ToArray());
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
