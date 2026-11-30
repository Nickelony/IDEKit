namespace Nickelony.Toolkit.EditorConfig.Tests;

/// <summary>
/// Pins the glob of a section header to the behavior that the EditorConfig specification and the glob cases of the
/// official core test suite describe. The cases are written from that documented behavior, one row for each path that
/// must match and one for each path that must not.
/// </summary>
[TestClass]
public sealed class EditorConfigGlobConformanceTests
{
	[TestMethod]
	[DataRow("a*e.c", "ace.c", true, DisplayName = "star: one character")]
	[DataRow("a*e.c", "ae.c", true, DisplayName = "star: no character")]
	[DataRow("a*e.c", "abcde.c", true, DisplayName = "star: several characters")]
	[DataRow("a*e.c", "a/e.c", false, DisplayName = "star: never over a separator")]
	[DataRow("Bar/*", "Bar/foo.txt", true, DisplayName = "star: after a separator")]
	[DataRow("Bar/*", "Bar/.editorconfig", true, DisplayName = "star: matches a dot file after a separator")]
	[DataRow("Bar/*", "bat/Bar/foo.txt", false, DisplayName = "star: a glob with a separator is anchored")]
	[DataRow("*", ".editorconfig", true, DisplayName = "star: matches a dot file")]
	[DataRow("*", "a/e.c", true, DisplayName = "star: a glob with no separator matches at any depth")]
	[DataRow("som?.c", "some.c", true, DisplayName = "question: one character")]
	[DataRow("som?.c", "som.c", false, DisplayName = "question: not zero characters")]
	[DataRow("som?.c", "something.c", false, DisplayName = "question: not several characters")]
	[DataRow("som?.c", "som/.c", false, DisplayName = "question: never a separator")]
	public void StarAndQuestionMark_MatchWithinOneFolderName(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("a**z.c", "amnz.c", true, DisplayName = "double star: inside a name")]
	[DataRow("a**z.c", "a/z.c", true, DisplayName = "double star: over a separator at the end of a folder")]
	[DataRow("a**z.c", "a/mn/z.c", true, DisplayName = "double star: over several folders")]
	[DataRow("b/**z.c", "b/z.c", true, DisplayName = "double star: after a separator, no characters")]
	[DataRow("b/**z.c", "b/mn/z.c", true, DisplayName = "double star: after a separator, several folders")]
	[DataRow("b/**z.c", "bmnz.c", false, DisplayName = "double star: the separator of the glob is required")]
	[DataRow("c**/z.c", "c/z.c", true, DisplayName = "double star: before a separator, no characters")]
	[DataRow("c**/z.c", "cmn/z.c", true, DisplayName = "double star: before a separator, characters")]
	[DataRow("c**/z.c", "cmnz.c", false, DisplayName = "double star: before a separator, the separator is required")]
	[DataRow("c**/z.c", "c/mnz.c", false, DisplayName = "double star: before a separator, the name must be z.c")]
	[DataRow("d/**/z.c", "d/z.c", true, DisplayName = "double star: between separators it matches no folder")]
	[DataRow("d/**/z.c", "d/mn/z.c", true, DisplayName = "double star: between separators it matches folders")]
	[DataRow("d/**/z.c", "dmnz.c", false, DisplayName = "double star: between separators, the first separator is required")]
	[DataRow("d/**/z.c", "d/mnz.c", false, DisplayName = "double star: between separators, the name must be z.c")]
	[DataRow("**/z.c", "z.c", true, DisplayName = "double star and a separator at the start: no folder")]
	[DataRow("**/z.c", "a/b/z.c", true, DisplayName = "double star and a separator at the start: folders")]
	[DataRow("**/z.c", "az.c", false, DisplayName = "double star and a separator at the start: the name must be z.c")]
	[DataRow("/**/z.c", "z.c", true, DisplayName = "a leading separator before a double star: no folder")]
	[DataRow("/**/z.c", "a/z.c", true, DisplayName = "a leading separator before a double star: a folder")]
	[DataRow("**/obj/**", "obj/a.cs", true, DisplayName = "obj folder at the top level")]
	[DataRow("**/obj/**", "src/App/obj/Debug/a.cs", true, DisplayName = "obj folder below other folders")]
	[DataRow("**/obj/**", "src/object/a.cs", false, DisplayName = "a folder that only starts with obj")]
	[DataRow("**/Migrations/*.cs", "Migrations/x.cs", true, DisplayName = "migrations at the top level")]
	[DataRow("**/Migrations/*.cs", "src/Migrations/x.cs", true, DisplayName = "migrations below a folder")]
	[DataRow("**/Migrations/*.cs", "src/Migrations/sub/x.cs", false, DisplayName = "star does not reach below the migrations folder")]
	[DataRow("**/*.Designer.cs", "Form1.Designer.cs", true, DisplayName = "designer file at the top level")]
	public void DoubleStar_MatchesAcrossSeparators(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("[ab].a", "a.a", true, DisplayName = "set: a member")]
	[DataRow("[ab].a", "c.a", false, DisplayName = "set: not a member")]
	[DataRow("[!ab].b", "c.b", true, DisplayName = "negated set: not a member")]
	[DataRow("[!ab].b", "a.b", false, DisplayName = "negated set: a member")]
	[DataRow("[d-g].c", "f.c", true, DisplayName = "set: inside a range")]
	[DataRow("[d-g].c", "h.c", false, DisplayName = "set: outside a range")]
	[DataRow("[!d-g].d", "h.d", true, DisplayName = "negated set: outside a range")]
	[DataRow("[!d-g].d", "f.d", false, DisplayName = "negated set: inside a range")]
	[DataRow("[abd-g].e", "e.e", true, DisplayName = "set: range and members together")]
	[DataRow("[-ab].f", "-.f", true, DisplayName = "set: a leading dash is a member")]
	[DataRow("[\\]ab].g", "].g", true, DisplayName = "set: an escaped close bracket is a member")]
	[DataRow("[ab]].g", "b].g", true, DisplayName = "set: a close bracket after the set is literal")]
	[DataRow("[!\\]ab].g", "c.g", true, DisplayName = "negated set: an escaped close bracket is a member")]
	[DataRow("[!\\]ab].g", "].g", false, DisplayName = "negated set: the escaped close bracket is excluded")]
	[DataRow("[!ab]].g", "c].g", true, DisplayName = "negated set: a close bracket after the set is literal")]
	[DataRow("ab[e/]cd.i", "ab[e/]cd.i", true, DisplayName = "set with a separator: the brackets are literal")]
	[DataRow("ab[e/]cd.i", "ab/cd.i", false, DisplayName = "set with a separator: no folder is matched")]
	[DataRow("ab[e/]cd.i", "abecd.i", false, DisplayName = "set with a separator: no member is matched")]
	[DataRow("ab[/c", "ab[/c", true, DisplayName = "a bracket that never closes is literal")]
	public void Sets_MatchOneCharacter(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("*.{py,js,html}", "test.py", true, DisplayName = "alternatives: first")]
	[DataRow("*.{py,js,html}", "test.html", true, DisplayName = "alternatives: last")]
	[DataRow("*.{py,js,html}", "test.pyc", false, DisplayName = "alternatives: whole word only")]
	[DataRow("{single}.b", "{single}.b", true, DisplayName = "braces without a comma match themselves")]
	[DataRow("{single}.b", "single.b", false, DisplayName = "braces without a comma are no choice")]
	[DataRow("{}.c", "{}.c", true, DisplayName = "empty braces match themselves")]
	[DataRow("{}.c", ".c", false, DisplayName = "empty braces are no empty choice")]
	[DataRow("a{b,c,}.d", "a.d", true, DisplayName = "an empty last alternative matches nothing")]
	[DataRow("a{b,c,}.d", "ac.d", true, DisplayName = "the other alternatives still match")]
	[DataRow("a{b,c,}.d", "a,.d", false, DisplayName = "the comma is a separator")]
	[DataRow("a{,b,,c,}.e", "a.e", true, DisplayName = "empty alternatives in the middle")]
	[DataRow("a{,b,,c,}.e", "ab.e", true, DisplayName = "empty alternatives, a word")]
	[DataRow("{.f", "{.f", true, DisplayName = "a brace that never closes is literal")]
	[DataRow("{.f", ".f", false, DisplayName = "a brace that never closes opens no choice")]
	[DataRow("{word,{also},this}.g", "word.g", true, DisplayName = "nested braces: outer word")]
	[DataRow("{word,{also},this}.g", "{also}.g", true, DisplayName = "nested braces: the inner pair is literal")]
	[DataRow("{word,{also},this}.g", "this.g", true, DisplayName = "nested braces: last word")]
	[DataRow("{word,{also},this}.g", "{also,this}.g", false, DisplayName = "nested braces: no spill over")]
	[DataRow("{word,{also},this}.g", "word,this}.g", false, DisplayName = "nested braces: the commas do not leak")]
	[DataRow("{{a,b},c}.k", "a.k", true, DisplayName = "nested choice at the start: first")]
	[DataRow("{{a,b},c}.k", "b.k", true, DisplayName = "nested choice at the start: second")]
	[DataRow("{{a,b},c}.k", "c.k", true, DisplayName = "nested choice at the start: outer")]
	[DataRow("{{a,b},c}.k", "{a,b}.k", false, DisplayName = "nested choice at the start: not literal")]
	[DataRow("{a,{b,c}}.l", "c.l", true, DisplayName = "nested choice at the end")]
	[DataRow("{a,{b,c}}.l", "{b,c}.l", false, DisplayName = "nested choice at the end: not literal")]
	[DataRow("{},b}.h", "{},b}.h", true, DisplayName = "a close brace that follows an empty pair is literal")]
	[DataRow("{{,b,c{d}.i", "{{,b,c{d}.i", true, DisplayName = "unbalanced braces are literal")]
	[DataRow("{{,b,c{d}.i", "b.i", false, DisplayName = "unbalanced braces open no choice")]
	[DataRow("{a\\,b,cd}.txt", "a,b.txt", true, DisplayName = "an escaped comma stays in its alternative")]
	[DataRow("{a\\,b,cd}.txt", "cd.txt", true, DisplayName = "an escaped comma: the other alternative")]
	[DataRow("{a\\,b,cd}.txt", "a.txt", false, DisplayName = "an escaped comma splits nothing")]
	[DataRow("{e,\\},f}.txt", "}.txt", true, DisplayName = "an escaped brace is an alternative")]
	[DataRow("{e,\\},f}.txt", "f.txt", true, DisplayName = "an escaped brace does not end the choice")]
	[DataRow("{g,\\\\,i}.txt", "g.txt", true, DisplayName = "an escaped backslash: first")]
	[DataRow("{g,\\\\,i}.txt", "i.txt", true, DisplayName = "an escaped backslash: last")]
	[DataRow("{some,a{*c,b}[ef]}.j", "some.j", true, DisplayName = "patterns inside braces: word")]
	[DataRow("{some,a{*c,b}[ef]}.j", "abe.j", true, DisplayName = "patterns inside braces: set")]
	[DataRow("{some,a{*c,b}[ef]}.j", "abce.j", true, DisplayName = "patterns inside braces: star")]
	[DataRow("{some,a{*c,b}[ef]}.j", "abg.j", false, DisplayName = "patterns inside braces: outside the set")]
	[DataRow("{some,a{*c,b}[ef]}.j", "ae.j", false, DisplayName = "patterns inside braces: a choice is required")]
	public void Braces_ChooseBetweenAlternatives(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("{3..120}", "3", true, DisplayName = "numeric range: first")]
	[DataRow("{3..120}", "15", true, DisplayName = "numeric range: inside")]
	[DataRow("{3..120}", "120", true, DisplayName = "numeric range: last")]
	[DataRow("{3..120}", "1", false, DisplayName = "numeric range: below")]
	[DataRow("{3..120}", "121", false, DisplayName = "numeric range: above")]
	[DataRow("{3..120}", "5a", false, DisplayName = "numeric range: not a whole number")]
	[DataRow("{3..120}", "060", false, DisplayName = "numeric range: a leading zero is no integer")]
	[DataRow("{-4..4}", "-3", true, DisplayName = "numeric range: negative number")]
	[DataRow("{-4..4}", "0", true, DisplayName = "numeric range: zero")]
	[DataRow("{-4..4}", "-5", false, DisplayName = "numeric range: below a negative first")]
	[DataRow("{3..1}", "2", false, DisplayName = "numeric range: a reversed pair is no range")]
	[DataRow("{3..1}", "{3..1}", true, DisplayName = "numeric range: a reversed pair is literal")]
	[DataRow("x{1..5}*.c", "x10.c", false, DisplayName = "numeric range: the number takes its longest digits")]
	[DataRow("x{1..5}*.c", "x1y.c", true, DisplayName = "numeric range: a number and then a star")]
	[DataRow("{a{1..3},b{4..6}}.c", "b5.c", true, DisplayName = "numeric range: a group in another alternative did not take part")]
	[DataRow("{a{1..3},b{4..6}}.c", "a2.c", true, DisplayName = "numeric range: the first alternative")]
	[DataRow("{a{1..3},b{4..6}}.c", "a5.c", false, DisplayName = "numeric range: outside the range of the first alternative")]
	[DataRow("{aardvark..antelope}", "{aardvark..antelope}", true, DisplayName = "alphabetic range: literal")]
	[DataRow("{aardvark..antelope}", "agreement", false, DisplayName = "alphabetic range: no range")]
	[DataRow("{aardvark..antelope}", "aardvark", false, DisplayName = "alphabetic range: no endpoint")]
	public void NumericRanges_MatchIntegersWithoutLeadingZeros(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("/test1/file.{java,js,rb}", "test1/file.js", true, DisplayName = "a leading separator is dropped")]
	[DataRow("test1/file.{java,js,rb}", "test1/file.js", true, DisplayName = "with and without the leading separator alike")]
	[DataRow("/test1/file.{java,js,rb}", "other/test1/file.js", false, DisplayName = "a separator anchors the glob")]
	[DataRow("*.{java,js,rb}", "a/b/file.rb", true, DisplayName = "no separator matches at any depth")]
	[DataRow("/*.c", "a.c", true, DisplayName = "a leading separator alone anchors the glob")]
	[DataRow("/*.c", "dir/a.c", false, DisplayName = "a leading separator alone, deeper")]
	[DataRow("src/", "src/a.c", false, DisplayName = "a glob that ends in a separator matches no file")]
	[DataRow("[a/b]", "a", false, DisplayName = "a separator in a set counts as no separator")]
	public void Anchoring_FollowsTheSeparatorsOutsideSets(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	[DataRow("test\\;.c", "test;.c", true, DisplayName = "an escaped semicolon is literal")]
	[DataRow("test\\#.c", "test#.c", true, DisplayName = "an escaped number sign is literal")]
	[DataRow("windows\\separator", "windowsseparator", true, DisplayName = "a backslash escapes the next character")]
	[DataRow("windows\\separator", "windows/separator", false, DisplayName = "a backslash is no folder separator")]
	[DataRow("windows\\\\separator2", "windows\\separator2", true, DisplayName = "an escaped backslash is a backslash")]
	[DataRow("windows\\\\separator2", "windows/separator2", false, DisplayName = "an escaped backslash is no separator")]
	[DataRow("中文.txt", "中文.txt", true, DisplayName = "characters beyond ASCII match themselves")]
	[DataRow(" test 7 ", " test 7 ", true, DisplayName = "spaces of a glob are kept")]
	[DataRow("[z-a].x", "a.x", false, DisplayName = "a reversed set range matches nothing")]
	[DataRow("[!].x", "a.x", false, DisplayName = "an empty negated set matches nothing")]
	public void Escapes_AndLiterals_MatchTheirCharacters(string glob, string path, bool expected) => AssertMatch(glob, path, expected);

	[TestMethod]
	public void Glob_OfTheLongestLengthTheSpecificationRequires_Matches()
	{
		string name = new string('a', 1020) + ".txt";

		AssertMatch(name, name, true);
		AssertMatch("*" + name, "x" + name, true);
	}

	[TestMethod]
	[Timeout(30_000, CooperativeCancellation = true)]
	public void Glob_WithManyStars_MatchesWithTheEngineThatDoesNotBacktrack()
	{
		// A time limit would turn a slow match into a false result, so the engine is asserted and not the answer alone.
		EditorConfigGlob glob = EditorConfigGlob.Parse("*a*a*a*a*a*a*a*b");

		Assert.IsTrue(glob.UsesNonBacktrackingEngine);
		Assert.IsFalse(glob.IsMatch(new string('a', 200)));
		Assert.IsTrue(glob.IsMatch(new string('a', 200) + "b"));
	}

	[TestMethod]
	public void Glob_TooLargeForTheLinearEngine_MatchesWithTheBacktrackingFallback()
	{
		string name = new string('a', 1020) + ".txt";
		EditorConfigGlob glob = EditorConfigGlob.Parse(name);

		Assert.IsFalse(glob.UsesNonBacktrackingEngine);
		Assert.IsTrue(glob.IsMatch(name));
	}

	private static void AssertMatch(string glob, string path, bool expected)
	{
		bool actual = EditorConfigGlob.Parse(glob).IsMatch(path);

		Assert.AreEqual(expected, actual, $"The glob '{glob}' {(expected ? "must match" : "must not match")} the path '{path}'.");
	}
}
