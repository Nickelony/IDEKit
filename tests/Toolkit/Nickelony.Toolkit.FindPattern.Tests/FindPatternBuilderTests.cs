using System.Globalization;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FindPattern.Tests;

/// <summary>
/// Covers the pattern and the options that the find bar of an editor and the search of a folder both build.
/// </summary>
[TestClass]
public sealed class FindPatternBuilderTests
{
	// The guard that keeps a match from starting or ending between the CR and the LF of one line terminator.
	private const string Guard = @"(?!(?<=\r)\n)";

	private static string Guarded(string body) => Guard + "(?:" + body + ")" + Guard;

	[TestMethod]
	public void Build_LiteralTextIsEscaped() => Assert.AreEqual(@"a\.b", FindPatternBuilder.Build("a.b", useRegex: false, matchWholeWord: false));

	[TestMethod]
	public void Build_RegexIsGuardedAtBothEnds() =>
		Assert.AreEqual(Guarded("a.b"), FindPatternBuilder.Build("a.b", useRegex: true, matchWholeWord: false));

	[TestMethod]
	public void Build_LiteralTextWithALineTerminator_IsGuardedAndLiteralTextWithoutOneIsNot()
	{
		Assert.AreEqual(Guarded(@"a\r\nb"), FindPatternBuilder.Build("a\r\nb", useRegex: false, matchWholeWord: false));
		Assert.AreEqual(Guarded(@"(?:\r\n|\n)b"), FindPatternBuilder.Build("\nb", useRegex: false, matchWholeWord: false));
		Assert.AreEqual("ab", FindPatternBuilder.Build("ab", useRegex: false, matchWholeWord: false));
	}

	[TestMethod]
	public void Build_ALineFeedOutsideAClass_MatchesAWholeCrlfAndAPairStaysAsTyped()
	{
		Assert.AreEqual(Guarded(@"a(?:\r\n|\n)+"), FindPatternBuilder.Build(@"a\n+", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded(@"a\r\nb"), FindPatternBuilder.Build(@"a\r\nb", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded(@"[\n]"), FindPatternBuilder.Build(@"[\n]", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded(@"\\n"), FindPatternBuilder.Build(@"\\n", useRegex: true, matchWholeWord: false));
	}

	[TestMethod]
	public void Build_ARegexMatch_NeverStartsOrEndsBetweenTheCrAndTheLfOfALineTerminator()
	{
		var regex = new Regex(FindPatternBuilder.Build(".+", useRegex: true, matchWholeWord: false), RegexOptions.Multiline);
		Assert.AreSequenceEqual(["ab", "cd"], [.. regex.Matches("ab\r\ncd\r\n").Select(match => match.Value)]);
	}

	[TestMethod]
	public void Build_WholeWordWrapsPatternInBoundaries() =>
		Assert.AreEqual(@"\bword\b", FindPatternBuilder.Build("word", useRegex: false, matchWholeWord: true));

	[TestMethod]
	public void Build_BlankFindTextReturnsEmpty() =>
		Assert.AreEqual(string.Empty, FindPatternBuilder.Build(string.Empty, useRegex: false, matchWholeWord: false));

	[TestMethod]
	public void Build_ADollarOutsideAnAnchor_StaysAsTyped()
	{
		Assert.AreEqual(Guarded(@"\$5"), FindPatternBuilder.Build(@"\$5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("[$]5"), FindPatternBuilder.Build("[$]5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("[^$]5"), FindPatternBuilder.Build("[^$]5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("[]$]5"), FindPatternBuilder.Build("[]$]5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("[a-z-[$]]5"), FindPatternBuilder.Build("[a-z-[$]]5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("(?#$)5"), FindPatternBuilder.Build("(?#$)5", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(@"\$5", FindPatternBuilder.Build("$5", useRegex: false, matchWholeWord: false));
	}

	[TestMethod]
	public void Build_AnExtendedPatternThatEndsInAComment_KeepsItsClosingGuard()
	{
		string pattern = FindPatternBuilder.Build("(?x)a b # the pair", useRegex: true, matchWholeWord: false);

		Assert.AreEqual(Guarded("(?x)a b # the pair\n"), pattern);
		Assert.IsTrue(new Regex(pattern, RegexOptions.Multiline).IsMatch("ab"));
	}

	[TestMethod]
	public void Build_AnExtendedGroupWithAComment_ClosesAtItsLineBreakInAWholeWordMatch()
	{
		string pattern = FindPatternBuilder.Build("(?x: a|b # either\n)", useRegex: true, matchWholeWord: true);
		var regex = new Regex(pattern, RegexOptions.Multiline);

		Assert.IsTrue(regex.IsMatch("x a y"));
		Assert.IsFalse(regex.IsMatch("xay"));
	}

	[TestMethod]
	public void Build_AnOptionGroupInsideAGroup_LeavesTheEnclosingGroupAlone()
	{
		var nested = new Regex(FindPatternBuilder.Build("(a(?x)b # c\n|d)", useRegex: true, matchWholeWord: false), RegexOptions.Multiline);
		var prefixed = new Regex(FindPatternBuilder.Build("(?:(?x) b # note\n | z)$", useRegex: true, matchWholeWord: false), RegexOptions.Multiline);

		Assert.IsTrue(nested.IsMatch("ab"));
		Assert.IsTrue(nested.IsMatch("d"));
		Assert.IsTrue(prefixed.IsMatch("b"));
		Assert.IsTrue(prefixed.IsMatch("z"));
	}

	[TestMethod]
	public void Build_AHashOutsideAnExtendedPattern_IsTextAndGetsNoLineBreak()
	{
		Assert.AreEqual(Guarded("a#b"), FindPatternBuilder.Build("a#b", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("(?x:a#b\n)#"), FindPatternBuilder.Build("(?x:a#b\n)#", useRegex: true, matchWholeWord: false));
		Assert.AreEqual(Guarded("(?x)a#b\n(?-x)#"), FindPatternBuilder.Build("(?x)a#b\n(?-x)#", useRegex: true, matchWholeWord: false));
	}

	[TestMethod]
	public void Build_ALineBreakInAnExtendedPattern_StaysWhiteSpace()
	{
		string pattern = FindPatternBuilder.Build("(?x)a\nb", useRegex: true, matchWholeWord: false);

		Assert.AreEqual(Guarded("(?x)a\nb"), pattern);
		Assert.IsTrue(new Regex(pattern, RegexOptions.Multiline).IsMatch("ab"));
	}

	[TestMethod]
	public void Build_ADollarAnchor_NeverHoldsBetweenTheCharactersOfACrlf()
	{
		var regex = new Regex(FindPatternBuilder.Build("$", useRegex: true, matchWholeWord: false), RegexOptions.Multiline);
		Assert.AreSequenceEqual([1, 4, 6], [.. regex.Matches("a\r\nb\nc").Select(match => match.Index)]);
	}

	[TestMethod]
	public void Build_WholeWordRegexAlternation_KeepsBothBoundaries()
	{
		string pattern = FindPatternBuilder.Build("foo|bar", useRegex: true, matchWholeWord: true);

		Assert.AreEqual(@"\b(?:" + Guarded("foo|bar") + @")\b", pattern);
		Assert.IsFalse(Regex.IsMatch("foobar", pattern));
		Assert.IsTrue(Regex.IsMatch("foo bar", pattern));
	}

	[TestMethod]
	public void Build_NullFindText_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => FindPatternBuilder.Build(null!, useRegex: false, matchWholeWord: false));

	[TestMethod]
	public void BuildOptions_IgnoresCaseUnlessRequestedAndAnchorsAtEachLine()
	{
		Assert.AreEqual(RegexOptions.Multiline, FindPatternBuilder.BuildOptions(matchCase: true));

		Assert.AreEqual(
			RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			FindPatternBuilder.BuildOptions(matchCase: false)
		);
	}

	[TestMethod]
	[DoNotParallelize]
	public void BuildOptions_UnderTurkishCulture_MatchWithInvariantCaseFolding()
	{
		RegexOptions options = FindPatternBuilder.BuildOptions(matchCase: false);

		CultureInfo originalCulture = CultureInfo.CurrentCulture;
		CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

		try
		{
			// Turkish casing maps 'I' and 'i' to different letters, so culture-aware case folding
			// would refuse this match; the invariant options keep the result culture-independent.
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
			CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");

			Assert.IsTrue(Regex.IsMatch("if (x)", FindPatternBuilder.Build("IF", useRegex: false, matchWholeWord: false), options));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	[TestMethod]
	public void Build_LineAnchorsOverLfAndCrlfText_BracketTheMatchesOfEachLine()
	{
		foreach ((string text, string pattern, string bracketed) in TestLineAnchors.All)
		{
			var regex = new Regex(
				FindPatternBuilder.Build(pattern, useRegex: true, matchWholeWord: false),
				FindPatternBuilder.BuildOptions(matchCase: true)
			);

			Assert.AreEqual(bracketed, regex.Replace(text, "[$0]"), $"pattern {pattern}");
		}
	}
}
