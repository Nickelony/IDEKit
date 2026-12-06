using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileSearch.Tests;

public sealed partial class FileSearchOperationsTests
{
	private static string Apply(string text, IReadOnlyList<FileSearchEdit> edits)
	{
		var lineStarts = new List<int> { 0 };

		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] == '\n')
				lineStarts.Add(index + 1);
		}

		string result = text;

		foreach (FileSearchEdit edit in edits.Reverse())
		{
			int start = lineStarts[edit.Line] + edit.Character;
			int end = lineStarts[edit.EndLine] + edit.EndCharacter;

			result = string.Concat(result.AsSpan(0, start), edit.NewText, result.AsSpan(end));
		}

		return result;
	}

	[TestMethod]
	public void PlanReplacement_ALiteral_NamesTheRangeOfEachMatchWithTheReplacementAsTyped()
	{
		IReadOnlyList<FileSearchEdit> edits = FileSearchOperations.PlanReplacement("a total\nTotal b", new FileSearchQuery("total"), "$1sum");

		Assert.AreSequenceEqual(
			[
				new FileSearchEdit(Line: 0, Character: 2, EndLine: 0, EndCharacter: 7, NewText: "$1sum"),
				new FileSearchEdit(Line: 1, Character: 0, EndLine: 1, EndCharacter: 5, NewText: "$1sum"),
			],

			[.. edits]
		);
	}

	[TestMethod]
	public void PlanReplacement_ARegularExpression_ExpandsTheGroupsOfEachMatch()
	{
		IReadOnlyList<FileSearchEdit> edits = FileSearchOperations.PlanReplacement(
			"get(a) get(bb)",
			new FileSearchQuery(@"get\((\w+)\)") { UseRegex = true },
			"read($1)"
		);

		Assert.AreEqual("read(a) read(bb)", Apply("get(a) get(bb)", edits));
	}

	[TestMethod]
	public void PlanReplacement_LineAnchorsOverLfAndCrlfText_BracketTheSameMatchesAsTheFindBar()
	{
		foreach ((string text, string pattern, string bracketed) in TestLineAnchors.All)
		{
			var query = new FileSearchQuery(pattern) { UseRegex = true, MatchCase = true };
			Assert.AreEqual(bracketed, Apply(text, FileSearchOperations.PlanReplacement(text, query, "[$0]")), $"pattern {pattern}");
		}
	}

	[TestMethod]
	public void PlanReplacement_ALineFeedPattern_ReplacesAWholeCrlfSoNoLoneCharacterRemains()
	{
		var query = new FileSearchQuery(@"\n") { UseRegex = true };
		Assert.AreEqual("a b c", Apply("a\r\nb\nc", FileSearchOperations.PlanReplacement("a\r\nb\nc", query, " ")));
	}

	[TestMethod]
	public void PlanReplacement_ADollarAnchorOverCrlfLines_NamesEveryLineAndNoPositionInsideALineBreak()
	{
		var query = new FileSearchQuery(@"foo$") { UseRegex = true };

		IReadOnlyList<FileSearchEdit> lf = FileSearchOperations.PlanReplacement("foo\nfoo\n", query, "X");
		IReadOnlyList<FileSearchEdit> crlf = FileSearchOperations.PlanReplacement("foo\r\nfoo\r\n", query, "X");

		Assert.AreSequenceEqual(
			[
				new FileSearchEdit(Line: 0, Character: 0, EndLine: 0, EndCharacter: 3, NewText: "X"),
				new FileSearchEdit(Line: 1, Character: 0, EndLine: 1, EndCharacter: 3, NewText: "X"),
			],

			[.. crlf]
		);

		Assert.AreSequenceEqual([.. lf], [.. crlf]);
	}

	[TestMethod]
	public void PlanReplacement_TrailingWhiteSpaceOverCrlfLines_StopsBeforeTheLineBreak()
	{
		var query = new FileSearchQuery(@"[ \t]+$") { UseRegex = true };

		IReadOnlyList<FileSearchEdit> edits = FileSearchOperations.PlanReplacement("a  \r\nb\t\r\nc\r\n", query, string.Empty);

		Assert.AreSequenceEqual(
			[
				new FileSearchEdit(Line: 0, Character: 1, EndLine: 0, EndCharacter: 3, NewText: string.Empty),
				new FileSearchEdit(Line: 1, Character: 1, EndLine: 1, EndCharacter: 2, NewText: string.Empty),
			],

			[.. edits]
		);
	}

	[TestMethod]
	public void PlanReplacement_AMatchOverLines_NamesTheEndOnTheLastLine()
	{
		const string Text = "begin\nmiddle\nend after";

		IReadOnlyList<FileSearchEdit> edits = FileSearchOperations.PlanReplacement(
			Text,
			new FileSearchQuery(@"(?s)begin.*?end") { UseRegex = true },
			"X"
		);

		Assert.AreSequenceEqual([new FileSearchEdit(Line: 0, Character: 0, EndLine: 2, EndCharacter: 3, NewText: "X")], [.. edits]);
		Assert.AreEqual("X after", Apply(Text, edits));
	}

	[TestMethod]
	public void PlanReplacement_NoMatch_PlansNothing() =>
		Assert.IsEmpty(FileSearchOperations.PlanReplacement("nothing here", new FileSearchQuery("total"), "sum"));

	[TestMethod]
	public void PlanReplacement_TheCaseAndWholeWordOptions_DecideWhatIsReplaced()
	{
		const string Text = "sum Sum summary";

		string matchingCase = Apply(Text, FileSearchOperations.PlanReplacement(Text, new FileSearchQuery("sum") { MatchCase = true }, "X"));
		string wholeWords = Apply(Text, FileSearchOperations.PlanReplacement(Text, new FileSearchQuery("sum") { MatchWholeWord = true }, "X"));

		Assert.AreEqual("X Sum Xmary", matchingCase);
		Assert.AreEqual("X X summary", wholeWords);
	}

	[TestMethod]
	public void PlanReplacement_WithPreserveCase_GivesEachReplacementTheCaseShapeOfItsMatch()
	{
		const string Text = "sum Sum SUM";

		var query = new FileSearchQuery("sum");

		Assert.AreEqual("total Total TOTAL", Apply(Text, FileSearchOperations.PlanReplacement(Text, query, "total", preserveCase: true)));
		Assert.AreEqual("total total total", Apply(Text, FileSearchOperations.PlanReplacement(Text, query, "total")));
	}

	[TestMethod]
	public void PlanReplacement_WithPreserveCaseOverARegularExpression_ShapesTheExpandedText()
	{
		const string Text = "Foo=1";

		var query = new FileSearchQuery(@"(\w+)=(\d)") { UseRegex = true };

		Assert.AreEqual("Bar:1", Apply(Text, FileSearchOperations.PlanReplacement(Text, query, "bar:$2", preserveCase: true)));
	}

	[TestMethod]
	public async Task PlanReplacement_TwoFilesOfASearch_ReplaceIndependently()
	{
		using var host = new SearchTestHost();

		string first = host.Write("a.txt", "total = 1;\nreturn total;");
		string second = host.Write("b.txt", "print(total)");

		var query = new FileSearchQuery("total") { MatchWholeWord = true };
		SearchTestHost.SearchRun run = await host.SearchAsync(query);

		string[] replaced =
		[
			.. run.Files.Select(file =>
				Apply(File.ReadAllText(file.FilePath), FileSearchOperations.PlanReplacement(File.ReadAllText(file.FilePath), query, "sum"))
			),
		];

		Assert.AreSequenceEqual([first, second], [.. run.Files.Select(file => file.FilePath)]);
		Assert.AreSequenceEqual(["sum = 1;\nreturn sum;", "print(sum)"], replaced);
	}

	[TestMethod]
	public void PlanReplacement_ANullArgumentOrAnUnusableQuery_Throws()
	{
		var query = new FileSearchQuery("x");

		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.PlanReplacement(null!, query, "y"));
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.PlanReplacement("x", null!, "y"));
		Assert.ThrowsExactly<ArgumentNullException>(() => FileSearchOperations.PlanReplacement("x", query, null!));
		Assert.ThrowsExactly<ArgumentException>(() => FileSearchOperations.PlanReplacement("x", new FileSearchQuery(string.Empty), "y"));
		Assert.ThrowsExactly<RegexParseException>(() => FileSearchOperations.PlanReplacement("x", new FileSearchQuery("(") { UseRegex = true }, "y"));
	}
}
