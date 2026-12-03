using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies how a catalog finds the language of a file.</summary>
[TestClass]
public sealed partial class LanguageCatalogTests
{
	private static readonly LanguageDefinition s_lua = new("lua") { Extensions = [".lua"], FirstLinePattern = LuaShebang() };
	private static readonly LanguageDefinition s_typeScript = new("typescript") { Extensions = [".ts"] };
	private static readonly LanguageDefinition s_declarations = new("typescript-declarations") { Extensions = [".d.ts"] };
	private static readonly LanguageDefinition s_makefile = new("makefile") { FileNames = ["Makefile"], Extensions = ["mk"] };

	private static readonly LanguageCatalog s_catalog = new([s_lua, s_typeScript, s_declarations, s_makefile]);

	[TestMethod]
	[DataRow(@"C:\project\scripts\sample.lua", "lua", DisplayName = "AWindowsPath")]
	[DataRow("/home/user/sample.lua", "lua", DisplayName = "AUnixPath")]
	[DataRow("sample.lua", "lua", DisplayName = "ABareName")]
	[DataRow("SAMPLE.LUA", "lua", DisplayName = "TheExtensionIgnoresCase")]
	[DataRow("a.b.c.lua", "lua", DisplayName = "ADottedName")]
	[DataRow("lib.ts", "typescript", DisplayName = "TheShortExtension")]
	[DataRow("lib.d.ts", "typescript-declarations", DisplayName = "TheLongerExtensionWins")]
	[DataRow("Makefile", "makefile", DisplayName = "AnExactFileName")]
	[DataRow("makefile", "makefile", DisplayName = "TheFileNameIgnoresCase")]
	[DataRow("rules.mk", "makefile", DisplayName = "AnExtensionGivenWithoutItsDot")]
	public void AFile_IsFoundByItsName(string path, string expectedId) => Assert.AreEqual(expectedId, s_catalog.FindByPath(path)?.Id);

	[TestMethod]
	[DataRow("notes.txt", DisplayName = "AnUnknownExtension")]
	[DataRow("lua", DisplayName = "ANameThatHoldsNoDot")]
	[DataRow("C:\\x.lua\\data", DisplayName = "ADotInAFolder")]
	[DataRow("", DisplayName = "AnEmptyPath")]
	public void AFileNoLanguageClaims_IsNotFound(string path) => Assert.IsNull(s_catalog.FindByPath(path));

	[TestMethod]
	public void TheFirstLine_DecidesWhenTheNameDoesNot()
	{
		Assert.AreEqual("lua", s_catalog.FindByPath("run", "#!/usr/bin/env lua")?.Id);
		Assert.IsNull(s_catalog.FindByPath("run", "#!/bin/sh"));
		Assert.IsNull(s_catalog.FindByPath("run"));
	}

	[TestMethod]
	public void TheName_BeatsTheFirstLine() => Assert.AreEqual("typescript", s_catalog.FindByPath("run.ts", "#!/usr/bin/env lua")?.Id);

	[TestMethod]
	public void ALaterDefinition_OverridesAnEarlierOneThatClaimsTheSameName()
	{
		var other = new LanguageDefinition("other-lua") { Extensions = [".lua"] };

		Assert.AreEqual("other-lua", new LanguageCatalog([s_lua, other]).FindByPath("a.lua")?.Id);
		Assert.AreEqual("lua", new LanguageCatalog([other, s_lua]).FindByPath("a.lua")?.Id);
	}

	[TestMethod]
	public void ALaterDefinition_WinsTheFirstLineToo()
	{
		var other = new LanguageDefinition("other") { FirstLinePattern = AnyShebang() };
		Assert.AreEqual("other", new LanguageCatalog([s_lua, other]).FindByPath("run", "#!/usr/bin/env lua")?.Id);
	}

	[TestMethod]
	public void AFirstLinePattern_ThatRunsPastItsTimeout_DoesNotMatch()
	{
		var slow = new LanguageDefinition("slow") { FirstLinePattern = new Regex("^(a+)+$", RegexOptions.None, TimeSpan.FromMilliseconds(20)) };
		Assert.IsNull(new LanguageCatalog([slow]).FindByPath("run", new string('a', 60) + "!"));
	}

	[TestMethod]
	public void TheIdentifier_IsFoundWithoutRegardToCase()
	{
		Assert.IsTrue(s_catalog.TryGetLanguage("LUA", out LanguageDefinition? lua));
		Assert.AreSame(s_lua, lua);
		Assert.IsFalse(s_catalog.TryGetLanguage("basic", out _));
	}

	[TestMethod]
	public void TheLanguages_KeepTheOrderGiven() =>
		Assert.AreSequenceEqual([s_lua, s_typeScript, s_declarations, s_makefile], [.. s_catalog.Languages]);

	[TestMethod]
	public void AnEmptyCatalog_FindsNothing()
	{
		var catalog = new LanguageCatalog([]);

		Assert.IsEmpty(catalog.Languages);
		Assert.IsNull(catalog.FindByPath("a.lua", "#!lua"));
		Assert.IsFalse(catalog.TryGetLanguage("lua", out _));
	}

	[TestMethod]
	public void ABadArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new LanguageCatalog(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new LanguageCatalog([null!]));
		Assert.ThrowsExactly<ArgumentNullException>(() => s_catalog.FindByPath(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => s_catalog.TryGetLanguage(null!, out _));
	}

	[TestMethod]
	public void ADefinition_ChecksAndCopiesItsMembers()
	{
		var extensions = new List<string> { ".lua" };
		var definition = new LanguageDefinition("lua") { Extensions = extensions };

		extensions.Clear();

		Assert.AreSequenceEqual([".lua"], [.. definition.Extensions]);

		Assert.ThrowsExactly<ArgumentException>(() => new LanguageDefinition(" "));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LanguageDefinition("lua") { Extensions = null! });
		Assert.ThrowsExactly<ArgumentException>(() => _ = new LanguageDefinition("lua") { FileNames = [" "] });
	}

	[GeneratedRegex(@"^#!.*\blua\b")]
	private static partial Regex LuaShebang();

	[GeneratedRegex("^#!")]
	private static partial Regex AnyShebang();
}
