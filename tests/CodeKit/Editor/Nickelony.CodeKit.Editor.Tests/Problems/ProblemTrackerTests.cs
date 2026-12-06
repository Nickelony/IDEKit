using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class ProblemTrackerTests
{
	private static readonly DocumentUri s_first = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "first.lua"));
	private static readonly DocumentUri s_second = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "second.lua"));

	private static ProblemEntry Entry(
		DocumentUri documentUri,
		DiagnosticSeverity severity,
		string message,
		int line = 0,
		int start = 0,
		int end = 1,
		string? source = "lua",
		string? project = "Game"
	)
	{
		return new(documentUri, severity, message, Range: new TextPositionRange(new TextPosition(line, start), new TextPosition(line, end)))
		{
			Source = source,
			Project = project,
		};
	}

	[TestMethod]
	public void Groups_DefaultGrouping_NestsDocumentsUnderProjectsWithCounts()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "unused", line: 3),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "undefined", line: 7),
			]
		);

		tracker.SetDocumentProblems(s_second, [Entry(documentUri: s_second, severity: DiagnosticSeverity.Hint, message: "style", project: "Tools")]);

		IReadOnlyList<ProblemGroup> groups = tracker.Groups;

		Assert.AreSequenceEqual(["Game", "Tools"], [.. groups.Select(group => group.Label)]);

		ProblemGroup game = groups[0];

		Assert.AreEqual(ProblemGroupKind.Project, game.Kind);
		Assert.AreEqual(new ProblemCounts(Errors: 1, Warnings: 1, Information: 0, Hints: 0), game.Counts);
		Assert.AreEqual(2, game.Counts.Total);

		ProblemGroup file = game.Children.Single();

		Assert.AreEqual(ProblemGroupKind.Document, file.Kind);
		Assert.AreEqual("first.lua", file.Label);
		Assert.IsEmpty(file.Children);

		// The error comes before the warning, whatever line each is on.
		Assert.AreSequenceEqual(["undefined", "unused"], [.. file.Entries.Select(entry => entry.Message)]);
		Assert.AreEqual(new ProblemCounts(Errors: 1, Warnings: 1, Information: 0, Hints: 1), tracker.TotalCounts);
	}

	[TestMethod]
	public void Groups_BySourceThenProjectThenFile_NestsThreeLevels()
	{
		var tracker = new ProblemTracker(
			new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.Project, ProblemGroupKind.Document] }
		);

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "a", source: "roslyn"),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "b", source: "lua"),
			]
		);

		ProblemGroup roslyn = tracker.Groups.Single(group => group.Label == "roslyn");
		ProblemGroup project = roslyn.Children.Single();

		Assert.AreEqual(ProblemGroupKind.Source, roslyn.Kind);
		Assert.AreEqual("Game", project.Label);
		Assert.AreEqual("first.lua", project.Children.Single().Label);
		Assert.AreEqual("a", project.Children.Single().Entries.Single().Message);
	}

	[TestMethod]
	public void Groups_TheProblemsOfAFile_AreOrderedBySeverityThenPlaceAndNoSeverityComesLast()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(documentUri: s_first, severity: DiagnosticSeverity.None, message: "plain", line: 0),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "late warning", line: 9),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "early warning", line: 2),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "same line, further right", line: 2, start: 5, end: 6),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Hint, message: "hint", line: 1),
			]
		);

		Assert.AreSequenceEqual(
			["early warning", "same line, further right", "late warning", "hint", "plain"],
			[.. tracker.Groups.Single().Children.Single().Entries.Select(entry => entry.Message)]
		);

		Assert.AreEqual(new ProblemCounts(Errors: 0, Warnings: 3, Information: 0, Hints: 2), tracker.TotalCounts);
	}

	[TestMethod]
	public void Groups_AProblemWithNoProject_FallsUnderANamedGroup()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "a", project: null)]);

		Assert.AreEqual("(no project)", tracker.Groups.Single().Label);
	}

	[TestMethod]
	public void SetFilter_BySeverityAndText_ShowsOnlyTheMatchingProblemsAndKeepsTheTotal()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(s_first, DiagnosticSeverity.Error, "undefined name"),
				Entry(s_first, DiagnosticSeverity.Warning, "unused name"),
				Entry(s_first, DiagnosticSeverity.Warning, "shadowed"),
			]
		);

		tracker.SetFilter(
			new ProblemFilter
			{
				Severities = new HashSet<DiagnosticSeverity> { DiagnosticSeverity.Warning },
				Text = "NAME",
			}
		);

		ProblemGroup file = tracker.Groups.Single().Children.Single();

		Assert.AreSequenceEqual(["unused name"], [.. file.Entries.Select(entry => entry.Message)]);
		Assert.AreEqual(1, tracker.ShownCounts.Total);
		Assert.AreEqual(3, tracker.TotalCounts.Total);

		tracker.SetFilter(ProblemFilter.None);

		Assert.AreEqual(3, tracker.ShownCounts.Total);
	}

	[TestMethod]
	public void SetFilter_TextOfTheFileName_MatchesItsProblems()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "a")]);
		tracker.SetDocumentProblems(s_second, [Entry(s_second, DiagnosticSeverity.Error, "b")]);

		tracker.SetFilter(new ProblemFilter { Text = "second" });

		Assert.AreEqual("second.lua", tracker.Groups.Single().Children.Single().Label);
	}

	[TestMethod]
	public void SetDocumentProblems_AnEmptyListOrARemove_DropsTheDocumentAndItsGroup()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "a")]);
		tracker.SetDocumentProblems(s_second, [Entry(s_second, DiagnosticSeverity.Error, "b")]);

		tracker.SetDocumentProblems(s_first, []);

		Assert.AreEqual(1, tracker.TotalCounts.Total);
		Assert.IsTrue(tracker.RemoveDocumentProblems(s_second));
		Assert.IsFalse(tracker.RemoveDocumentProblems(s_second));
		Assert.IsEmpty(tracker.Groups);
	}

	[TestMethod]
	public void SetDocumentProblems_ASecondSetOfTheSameDocument_ReplacesTheFirst()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "old")]);
		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Warning, "new")]);

		Assert.AreSequenceEqual(["new"], [.. tracker.Groups.Single().Children.Single().Entries.Select(entry => entry.Message)]);
	}

	[TestMethod]
	public void HandleTextChanged_AnInsertionAbove_MovesTheProblemDown()
	{
		var tracker = new ProblemTracker();
		string before = "local a = 1\nprint(b)\n";

		tracker.SetDocumentProblems(
			s_first,
			[Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "undefined b", line: 1, start: 6, end: 7)]
		);

		// Two lines are typed at the start of the file.
		string after = "-- one\n-- two\n" + before;

		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: before,
			changes: [TextChange.FromInsertedText(0, 0, "-- one\n-- two\n")],
			afterText: after
		);

		ProblemEntry moved = tracker.Groups.Single().Children.Single().Entries.Single();

		Assert.AreEqual(new TextPositionRange(new TextPosition(3, 6), new TextPosition(3, 7)), moved.Range);
	}

	[TestMethod]
	public void HandleTextChanged_TypingBeforeTheProblemOnItsLine_ShiftsTheColumns()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_first,
			[Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "undefined b", start: 6, end: 7)]
		);

		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: "print(b)",
			changes: [TextChange.FromInsertedText(0, 0, "  ")],
			afterText: "  print(b)"
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 8), new TextPosition(0, 9)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_TypingAtTheEdgesOfAProblem_DoesNotGrowIt()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "bad", start: 6, end: 9)]);

		// A character typed right before the word, and one typed right after it in the text that the first change left.
		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: "print(bad)",
			changes: [TextChange.FromInsertedText(6, 0, "x"), TextChange.FromInsertedText(10, 0, "y")],
			afterText: "print(xbady)"
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 7), new TextPosition(0, 10)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_AnEditInsideTheProblem_StretchesIt()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "bad", start: 6, end: 9)]);

		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: "print(bad)",
			changes: [TextChange.FromInsertedText(8, 0, "dd")],
			afterText: "print(baddd)"
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 11)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_DeletingAllTheTextOfAProblem_LeavesAnEmptyRangeWhereItWas()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "bad", start: 6, end: 9)]);
		tracker.HandleTextChanged(documentUri: s_first, beforeText: "print(bad)", changes: [new TextChange(6, 3, 0)], afterText: "print()");

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 6)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_ReplacingTheTextOfAProblem_KeepsTheRangeOverTheReplacement()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "bad", start: 6, end: 9)]);

		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: "print(bad)",
			changes: [TextChange.FromInsertedText(6, 3, "good!")],
			afterText: "print(good!)"
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 6), new TextPosition(0, 11)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_AnEditAcrossTheStart_MovesTheStartToTheFrontOfTheReplacement()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "bad", start: 6, end: 9)]);

		// The two characters before the word and its first letter are replaced by one character, so the problem starts at that character.
		tracker.HandleTextChanged(
			documentUri: s_first,
			beforeText: "print(bad)",
			changes: [TextChange.FromInsertedText(4, 3, "x")],
			afterText: "prinxad)"
		);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(0, 4), new TextPosition(0, 7)),
			tracker.Groups.Single().Children.Single().Entries.Single().Range
		);
	}

	[TestMethod]
	public void HandleTextChanged_OnlyTheDocumentThatChanged_MovesItsProblems()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "a", start: 2, end: 3)]);
		tracker.SetDocumentProblems(s_second, [Entry(documentUri: s_second, severity: DiagnosticSeverity.Error, message: "b", start: 2, end: 3)]);

		tracker.HandleTextChanged(documentUri: s_first, beforeText: "abcd", changes: [TextChange.FromInsertedText(0, 0, "xx")], afterText: "xxabcd");

		ProblemGroup second = tracker.Groups.Single().Children.Single(group => group.Label == "second.lua");

		Assert.AreEqual(2, second.Entries.Single().Range.Start.Character);
	}

	[TestMethod]
	public void Groups_AListTakenBeforeAChange_IsLeftAsItWas()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "a")]);

		IReadOnlyList<ProblemGroup> before = tracker.Groups;

		tracker.SetDocumentProblems(s_second, [Entry(s_second, DiagnosticSeverity.Error, "b")]);

		Assert.AreEqual(1, before.Single().Counts.Total);
		Assert.AreEqual(2, tracker.Groups.Single().Counts.Total);
	}

	[TestMethod]
	public void SetDocumentProblems_AProblemThatNamesAnotherDocument_IsFiledUnderTheDocumentGiven()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_second, DiagnosticSeverity.Error, "a")]);

		ProblemEntry entry = tracker.Groups.Single().Children.Single().Entries.Single();

		Assert.AreEqual(s_first, entry.DocumentUri);
	}

	[TestMethod]
	public void SetDocumentProblems_TwoSpellingsOfOneDocument_ShareItUnderTheIdentityPolicy()
	{
		var options = new ProblemTrackerOptions
		{
			IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = new LocalPathComparisonPolicy(IgnoreCase: true) },
		};

		var tracker = new ProblemTracker(options);

		var lower = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "case.lua"));
		var upper = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "CASE.lua"));

		tracker.SetDocumentProblems(lower, [Entry(lower, DiagnosticSeverity.Error, "old")]);
		tracker.SetDocumentProblems(upper, [Entry(upper, DiagnosticSeverity.Warning, "new")]);

		Assert.AreEqual(1, tracker.TotalCounts.Total);
		Assert.IsTrue(tracker.RemoveDocumentProblems(lower));
		Assert.IsEmpty(tracker.Groups);
	}

	[TestMethod]
	public void Groups_BySource_LabelsAProblemOfNoSourceAndSortsTheGroupsByLabel()
	{
		var tracker = new ProblemTracker(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source] });

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "a", source: "roslyn"),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "b", source: null),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "c", source: "Lua"),
			]
		);

		Assert.AreSequenceEqual(["(no source)", "Lua", "roslyn"], [.. tracker.Groups.Select(group => group.Label)]);
		Assert.AreEqual("a", tracker.Groups.Single(group => group.Label == "roslyn").Entries.Single().Message);
	}

	[TestMethod]
	public void HandleTextChanged_ADocumentWithoutProblems_RaisesNothing()
	{
		var tracker = new ProblemTracker();
		int raised = 0;

		tracker.Changed += (_, _) => raised++;
		tracker.HandleTextChanged(documentUri: s_first, beforeText: "a", changes: [TextChange.FromInsertedText(0, 0, "b")], afterText: "ba");

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Changed_IsRaisedByEveryChangeOfTheProblemsAndTheFilter()
	{
		var tracker = new ProblemTracker();
		int raised = 0;

		tracker.Changed += (_, _) => raised++;

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "a")]);
		tracker.SetFilter(new ProblemFilter { Text = "a" });
		tracker.RemoveDocumentProblems(s_first);

		// A call that finds nothing to change raises nothing.
		tracker.SetFilter(new ProblemFilter { Text = "a" });
		tracker.SetDocumentProblems(s_second, []);
		tracker.RemoveDocumentProblems(s_second);
		tracker.Clear();

		Assert.AreEqual(3, raised);
	}

	[TestMethod]
	public void Entries_EveryProblemWhateverTheFilter_InTheOrderOfTheGroups()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(
			s_second,
			[Entry(documentUri: s_second, severity: DiagnosticSeverity.Hint, message: "style", project: "Tools")]
		);

		tracker.SetDocumentProblems(
			s_first,

			[
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Warning, message: "unused", line: 3),
				Entry(documentUri: s_first, severity: DiagnosticSeverity.Error, message: "undefined", line: 7),
			]
		);

		tracker.SetFilter(new ProblemFilter { Text = "unused" });

		Assert.AreEqual(1, tracker.ShownCounts.Total);

		// The project Game comes before Tools, and the error before the warning, as the groups list them.
		Assert.AreSequenceEqual(["undefined", "unused", "style"], [.. tracker.Entries.Select(entry => entry.Message)]);
	}

	[TestMethod]
	public void Entries_AListTakenBeforeAChange_IsLeftAsItWas()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "a")]);

		IReadOnlyList<ProblemEntry> before = tracker.Entries;

		tracker.SetDocumentProblems(s_second, [Entry(s_second, DiagnosticSeverity.Error, "b")]);

		Assert.HasCount(1, before);
		Assert.HasCount(2, tracker.Entries);

		tracker.Clear();

		Assert.IsEmpty(tracker.Entries);
	}

	[TestMethod]
	public void GetEntries_TheProblemsOfOneDocumentFromTheDocumentSetAndTheSourceSets_UnderTheIdentityPolicy()
	{
		var options = new ProblemTrackerOptions
		{
			IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = new LocalPathComparisonPolicy(IgnoreCase: true) },
		};

		var tracker = new ProblemTracker(options);

		var lower = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "case.lua"));
		var upper = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "CASE.lua"));

		tracker.SetDocumentProblems(lower, [Entry(lower, DiagnosticSeverity.Warning, "analysis")]);
		tracker.SetSourceProblems("build", [Entry(upper, DiagnosticSeverity.Error, "build"), Entry(s_second, DiagnosticSeverity.Error, "other")]);
		tracker.SetFilter(new ProblemFilter { Text = "nothing matches" });

		Assert.AreSequenceEqual(["build", "analysis"], [.. tracker.GetEntries(lower).Select(entry => entry.Message)]);
		Assert.AreSequenceEqual(["build", "analysis"], [.. tracker.GetEntries(upper).Select(entry => entry.Message)]);
		Assert.AreSequenceEqual(["other"], [.. tracker.GetEntries(s_second).Select(entry => entry.Message)]);
		Assert.IsEmpty(tracker.GetEntries(s_first));
	}

	[TestMethod]
	public void GetEntries_ANullDocument_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new ProblemTracker().GetEntries(null!));

	[TestMethod]
	public void SetDocumentProblems_ManyDocuments_ReplacesEachUnderOneChange()
	{
		var tracker = new ProblemTracker();
		int raised = 0;

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "old")]);
		tracker.SetDocumentProblems(s_second, [Entry(s_second, DiagnosticSeverity.Error, "gone")]);
		tracker.Changed += (_, _) => raised++;

		var third = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "third.lua"));

		tracker.SetDocumentProblems(
			new Dictionary<DocumentUri, IReadOnlyList<ProblemEntry>>
			{
				[s_first] = [Entry(s_first, DiagnosticSeverity.Warning, "new")],
				[s_second] = [],
				[third] = [Entry(third, DiagnosticSeverity.Hint, "added")],
			}
		);

		Assert.AreEqual(1, raised);
		Assert.AreSequenceEqual(["new", "added"], [.. tracker.Entries.Select(entry => entry.Message)]);
		Assert.IsEmpty(tracker.GetEntries(s_second));
	}

	[TestMethod]
	public void SetDocumentProblems_ManyDocumentsThatChangeNothing_RaisesNothing()
	{
		var tracker = new ProblemTracker();
		int raised = 0;

		tracker.Changed += (_, _) => raised++;

		tracker.SetDocumentProblems(new Dictionary<DocumentUri, IReadOnlyList<ProblemEntry>>());
		tracker.SetDocumentProblems(new Dictionary<DocumentUri, IReadOnlyList<ProblemEntry>> { [s_first] = [] });

		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void SetDocumentProblems_ManyDocumentsWithANullList_ThrowsAndChangesNothing()
	{
		var tracker = new ProblemTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, DiagnosticSeverity.Error, "kept")]);

		var problems = new Dictionary<DocumentUri, IReadOnlyList<ProblemEntry>>
		{
			[s_second] = [Entry(s_second, DiagnosticSeverity.Error, "new")],
			[s_first] = null!,
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SetDocumentProblems(problems));
		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SetDocumentProblems((IReadOnlyDictionary<DocumentUri, IReadOnlyList<ProblemEntry>>)null!));
		Assert.AreSequenceEqual(["kept"], [.. tracker.Entries.Select(entry => entry.Message)]);
	}

	[TestMethod]
	public void SetFilter_AnEqualFilterWithANewSetOfSeverities_RaisesChanged()
	{
		var tracker = new ProblemTracker();
		int raised = 0;

		tracker.Changed += (_, _) => raised++;

		tracker.SetFilter(new ProblemFilter { Severities = new HashSet<DiagnosticSeverity> { DiagnosticSeverity.Error } });
		tracker.SetFilter(new ProblemFilter { Severities = new HashSet<DiagnosticSeverity> { DiagnosticSeverity.Error } });

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void Options_GroupingThatIsEmptyOrRepeats_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ProblemTrackerOptions { Grouping = [] });
		Assert.ThrowsExactly<ArgumentException>(() => new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Document, ProblemGroupKind.Document] });
	}
}
