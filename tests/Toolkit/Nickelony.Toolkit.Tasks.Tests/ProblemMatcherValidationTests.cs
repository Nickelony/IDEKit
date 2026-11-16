namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Covers what a matcher rejects when it takes its patterns, so a mistake shows when the matcher is built
/// and not when a line arrives.
/// </summary>
[TestClass]
public sealed partial class ProblemMatcherValidationTests
{
	private static ProblemPattern MessagePattern() => new() { Regex = MessageGroupInvariant() };

	[TestMethod]
	public void Patterns_Null_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ProblemMatcher { Patterns = null! });

	[TestMethod]
	public void Patterns_Empty_Throws() => Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [] });

	[TestMethod]
	public void Patterns_ANullEntry_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [MessagePattern(), null!] });

	[TestMethod]
	public void Patterns_AReferenceToAGroupTheRegexLacks_Throws()
	{
		var pattern = new ProblemPattern { Regex = MessageGroup(), FileGroup = "path" };

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [pattern] });

		Assert.Contains("'path'", exception.Message);
	}

	[TestMethod]
	public void Patterns_ANumberedReferenceBeyondTheGroups_Throws()
	{
		var pattern = new ProblemPattern { Regex = UnnamedMessage(), MessageGroup = "2" };
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [pattern] });
	}

	[TestMethod]
	public void Patterns_NoPatternHoldsTheMessage_Throws()
	{
		var pattern = new ProblemPattern { Regex = LineNumber() };

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [pattern] });

		Assert.Contains("message", exception.Message);
	}

	[TestMethod]
	public void Patterns_TheMessageInAnEarlierPattern_IsEnough()
	{
		var header = new ProblemPattern { Regex = MessageBeforeColon() };
		var detail = new ProblemPattern { Regex = LineNumber() };

		var matcher = new ProblemMatcher { Patterns = [header, detail] };

		Assert.HasCount(2, matcher.Patterns);
	}

	[TestMethod]
	public void Patterns_ALoopOnASinglePattern_Throws()
	{
		ProblemPattern pattern = MessagePattern() with { IsLoop = true };
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [pattern] });
	}

	[TestMethod]
	public void Patterns_ALoopThatIsNotTheLastPattern_Throws()
	{
		ProblemPattern looping = MessagePattern() with { IsLoop = true };
		Assert.ThrowsExactly<ArgumentException>(() => _ = new ProblemMatcher { Patterns = [looping, MessagePattern()] });
	}

	[TestMethod]
	public void Patterns_ALoopOnTheLastOfTwo_IsAccepted()
	{
		ProblemPattern looping = MessagePattern() with { IsLoop = true };

		var matcher = new ProblemMatcher { Patterns = [MessagePattern(), looping] };

		Assert.HasCount(2, matcher.Patterns);
	}

	[TestMethod]
	public void Patterns_TheListOfTheCaller_IsCopied()
	{
		List<ProblemPattern> patterns = [MessagePattern()];

		var matcher = new ProblemMatcher { Patterns = patterns };
		patterns.Add(MessagePattern());

		Assert.HasCount(1, matcher.Patterns);
	}

	[TestMethod]
	public void Patterns_AMatcherCopiedWithAnotherSeverity_KeepsItsPatterns()
	{
		ProblemMatcher matcher = TestMatchers.Flat();

		ProblemMatcher copy = matcher with { DefaultSeverity = ProblemSeverity.Warning };

		Assert.AreSame(matcher.Patterns, copy.Patterns);
		Assert.IsNotNull(copy.CreateSession().HandleLine("a.cs(1,1): error E1: text"));
	}

	[GeneratedRegex("(?<message>.+)", RegexOptions.CultureInvariant)]
	private static partial Regex MessageGroupInvariant();

	[GeneratedRegex("(?<message>.+)")]
	private static partial Regex MessageGroup();

	[GeneratedRegex("(.+)")]
	private static partial Regex UnnamedMessage();

	[GeneratedRegex("(?<line>\\d+)")]
	private static partial Regex LineNumber();

	[GeneratedRegex("(?<message>.+):")]
	private static partial Regex MessageBeforeColon();
}
