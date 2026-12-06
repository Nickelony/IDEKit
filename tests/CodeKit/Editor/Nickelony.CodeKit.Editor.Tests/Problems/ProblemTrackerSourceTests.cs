using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Covers the problems that a tool reports by its source: the replacement as a whole, and how they live
/// beside the problems of a document.
/// </summary>
[TestClass]
public sealed class ProblemTrackerSourceTests
{
	private static readonly DocumentUri s_first = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "first.lua"));
	private static readonly DocumentUri s_second = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "second.lua"));

	private static ProblemEntry Entry(
		DocumentUri documentUri,
		string message,
		DiagnosticSeverity severity = DiagnosticSeverity.Error,
		int start = 0,
		int end = 1
	)
	{
		return new ProblemEntry(documentUri, severity, message, Range: new TextPositionRange(new TextPosition(0, start), new TextPosition(0, end)));
	}

	private static string[] Messages(ProblemTracker tracker) =>
		[.. tracker.Groups.SelectMany(source => source.Children).SelectMany(file => file.Entries).Select(entry => entry.Message).Order()];

	private static ProblemTracker SourceTracker() => new(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.Document] });

	[TestMethod]
	public void TheSameProblemOfASourceSetAndADocumentSet_IsNeverMergedAndCountsTwice()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, "unused")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "unused")]);

		Assert.AreEqual(2, tracker.TotalCounts.Total);
		Assert.AreEqual(2, tracker.ShownCounts.Total);
		Assert.HasCount(2, tracker.Entries);
		Assert.HasCount(2, tracker.GetEntries(s_first));
		Assert.AreEqual(2, tracker.Groups.Sum(group => group.Counts.Total));
	}

	[TestMethod]
	public void SetSourceProblems_FilesEachProblemUnderItsOwnDocumentAndStampsTheSource()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems("build", [Entry(s_first, "a"), Entry(s_second, "b"), Entry(documentUri: s_first, message: "c", start: 3, end: 4)]);

		ProblemGroup source = tracker.Groups.Single();

		Assert.AreEqual("build", source.Label);
		Assert.AreEqual(3, source.Counts.Total);
		Assert.AreSequenceEqual(["first.lua", "second.lua"], [.. source.Children.Select(file => file.Label)]);
		Assert.IsTrue(source.Children.SelectMany(file => file.Entries).All(entry => entry.Source == "build"));
	}

	[TestMethod]
	public void SetSourceProblems_ASecondSetOfTheSource_ReplacesTheFirstAsAWhole()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems("build", [Entry(s_first, "old one"), Entry(s_second, "old two")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "new")]);

		Assert.AreSequenceEqual(["new"], Messages(tracker));
		Assert.AreEqual(1, tracker.TotalCounts.Total);
	}

	[TestMethod]
	public void SetSourceProblems_AnEmptyList_RemovesTheSource()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems("build", [Entry(s_first, "a")]);
		tracker.SetSourceProblems("build", []);

		Assert.IsEmpty(tracker.Groups);
		Assert.AreEqual(0, tracker.TotalCounts.Total);
	}

	[TestMethod]
	public void SetSourceProblems_TwoSources_ReplaceOneAnotherNever()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems("build", [Entry(s_first, "build problem")]);
		tracker.SetSourceProblems("lint", [Entry(s_first, "lint problem")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "build again")]);

		Assert.AreSequenceEqual(["build again", "lint problem"], Messages(tracker));
		Assert.AreSequenceEqual(["build", "lint"], [.. tracker.Groups.Select(group => group.Label)]);
	}

	[TestMethod]
	public void SetSourceProblems_BesideTheProblemsOfADocument_ReplacesNoneOfThem()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, "from the server") with { Source = "lua" }]);

		tracker.SetSourceProblems("build", [Entry(s_first, "from the build")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "from the build again")]);

		Assert.AreSequenceEqual(["from the build again", "from the server"], Messages(tracker));

		tracker.SetDocumentProblems(s_first, [Entry(s_first, "from the server again") with { Source = "lua" }]);

		Assert.AreSequenceEqual(["from the build again", "from the server again"], Messages(tracker));
	}

	[TestMethod]
	public void Groups_ADocumentWithProblemsOfTwoChannels_IsOneDocumentGroupOfEachSource()
	{
		ProblemTracker tracker = new(new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Document] });

		tracker.SetDocumentProblems(s_first, [Entry(s_first, "from the server")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "from the build")]);

		ProblemGroup group = tracker.Groups.Single();

		Assert.AreEqual(2, group.Entries.Count);
		Assert.AreEqual(2, tracker.ShownCounts.Errors);
	}

	[TestMethod]
	public void Groups_TwoSpellingsOfOneDocumentInTwoChannels_ShareOneDocumentGroupUnderTheIdentityPolicy()
	{
		var options = new ProblemTrackerOptions
		{
			Grouping = [ProblemGroupKind.Document],
			IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = new LocalPathComparisonPolicy(IgnoreCase: true) },
		};

		var tracker = new ProblemTracker(options);

		var lower = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "case.lua"));
		var upper = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "problems", "CASE.lua"));

		tracker.SetDocumentProblems(lower, [Entry(lower, "from the server")]);
		tracker.SetSourceProblems("build", [Entry(upper, "from the build")]);

		Assert.AreEqual(2, tracker.Groups.Single().Entries.Count);
	}

	[TestMethod]
	public void RemoveDocumentProblems_LeavesTheProblemsOfASourceAlone()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetDocumentProblems(s_first, [Entry(s_first, "from the server")]);
		tracker.SetSourceProblems("build", [Entry(s_first, "from the build")]);

		Assert.IsTrue(tracker.RemoveDocumentProblems(s_first));
		Assert.AreSequenceEqual(["from the build"], Messages(tracker));
		Assert.IsFalse(tracker.RemoveDocumentProblems(s_first));
	}

	[TestMethod]
	public void Clear_RemovesTheProblemsOfASourceToo()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems("build", [Entry(s_first, "from the build")]);
		tracker.Clear();

		Assert.IsEmpty(tracker.Groups);
		Assert.AreEqual(0, tracker.TotalCounts.Total);
	}

	[TestMethod]
	public void HandleTextChanged_MovesTheProblemsOfASourceInThatDocumentOnly()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetSourceProblems(
			"build",
			[Entry(documentUri: s_first, message: "a", start: 2, end: 3), Entry(documentUri: s_second, message: "b", start: 2, end: 3)]
		);

		tracker.HandleTextChanged(documentUri: s_first, beforeText: "abcd", changes: [TextChange.FromInsertedText(0, 0, "xx")], afterText: "xxabcd");

		ProblemGroup files = tracker.Groups.Single();

		Assert.AreEqual(4, files.Children.Single(file => file.Label == "first.lua").Entries.Single().Range.Start.Character);
		Assert.AreEqual(2, files.Children.Single(file => file.Label == "second.lua").Entries.Single().Range.Start.Character);
	}

	[TestMethod]
	public void HandleTextChanged_ADocumentThatHoldsProblemsOfBothChannels_MovesBoth()
	{
		ProblemTracker tracker = SourceTracker();

		tracker.SetDocumentProblems(s_first, [Entry(documentUri: s_first, message: "from the server", start: 2, end: 3)]);
		tracker.SetSourceProblems("build", [Entry(documentUri: s_first, message: "from the build", start: 2, end: 3)]);

		tracker.HandleTextChanged(documentUri: s_first, beforeText: "abcd", changes: [TextChange.FromInsertedText(0, 0, "x")], afterText: "xabcd");

		Assert.IsTrue(
			tracker.Groups.SelectMany(source => source.Children).SelectMany(file => file.Entries).All(entry => entry.Range.Start.Character == 3)
		);
	}

	[TestMethod]
	public void Changed_IsRaisedWhenASourceSetChangesAndNotWhenItRemovesAnUnknownSource()
	{
		ProblemTracker tracker = SourceTracker();
		int raised = 0;

		tracker.Changed += (_, _) => raised++;

		tracker.SetSourceProblems("build", [Entry(s_first, "a")]);
		tracker.SetSourceProblems("build", []);
		tracker.SetSourceProblems("build", []);

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void SetSourceProblems_ABlankSource_Throws()
	{
		ProblemTracker tracker = SourceTracker();
		Assert.ThrowsExactly<ArgumentException>(() => tracker.SetSourceProblems(" ", [Entry(s_first, "a")]));
	}

	[TestMethod]
	public void SetSourceProblems_NullArguments_Throw()
	{
		ProblemTracker tracker = SourceTracker();

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SetSourceProblems(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.SetSourceProblems("build", null!));
	}
}
