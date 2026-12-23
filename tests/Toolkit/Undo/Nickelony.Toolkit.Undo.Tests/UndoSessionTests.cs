using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Plays random sessions and every short one, and compares the document with a replay of the changes that are done, as
/// <see cref="SessionTestHost"/> describes, and the answers with a model of the rules or, for one author without places,
/// of two plain lists.
/// </summary>
/// <remarks>
/// The seeds are fixed, so every run plays the same sessions. The environment variables <c>NICKELONY_UNDO_SESSIONS</c>
/// and <c>NICKELONY_UNDO_SESSION_LENGTH</c> set another number of random sessions and another length of the short ones.
/// </remarks>
[TestClass]
public sealed class UndoSessionTests
{
	private const string CountVariable = "NICKELONY_UNDO_SESSIONS";
	private const int DefaultCount = 10_000;

	private const string LengthVariable = "NICKELONY_UNDO_SESSION_LENGTH";
	private const int DefaultLength = 4;

	// One defect often breaks several properties, and the shortest sessions of the first few seeds show it.
	private const int ReportedCount = 5;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public Task SessionsOfSeveralAuthors_KeepTheDocumentThatTheDoneChangesLeave() =>
		PlayAsync(Read(CountVariable, DefaultCount), ScriptedSessionGenerator.Create);

	[TestMethod]
	public Task SessionsOfGroupsOverTwoHistories_KeepTheDocumentThatTheDoneChangesLeave() =>
		PlayAsync(Read(CountVariable, DefaultCount), ScriptedSessionGenerator.CreateAcrossHistories);

	[TestMethod]
	public Task SessionsOfSeveralAuthors_AnswerAsTheRulesSay() =>
		PlayAsync(Read(CountVariable, DefaultCount), ScriptedSessionGenerator.CreateForRules);

	[TestMethod]
	public Task SessionsOfOneAuthorWithoutPlaces_SeeTwoPlainLists() =>
		PlayAsync(Read(CountVariable, DefaultCount), ScriptedSessionGenerator.CreateForOneAuthor);

	[TestMethod]
	public Task EveryShortSession_OfTwoAuthors() => PlayAllAsync(ScriptedSessionSet.Authors);

	[TestMethod]
	public Task EveryShortSession_WithChangesInProgress() => PlayAllAsync(ScriptedSessionSet.ChangesInProgress);

	[TestMethod]
	public Task EveryShortSession_WithNestedGroups() => PlayAllAsync(ScriptedSessionSet.NestedGroups);

	[TestMethod]
	public Task EveryShortSession_WithASaveOnItsWay() => PlayAllAsync(ScriptedSessionSet.Saves);

	[TestMethod]
	public Task EveryShortSession_WithCapturesBesideASave() => PlayAllAsync(ScriptedSessionSet.SavesBesideCaptures);

	[TestMethod]
	public Task EveryShortSession_WithCallsWhileACaptureReads() => PlayAllAsync(ScriptedSessionSet.WhileACaptureReads, shorterBy: 1);

	[TestMethod]
	public Task EveryShortSession_OfTwoHistories() => PlayAllAsync(ScriptedSessionSet.TwoHistories);

	[TestMethod]
	public Task EveryShortSession_OverAHistoryWithoutSteps() => PlayAllAsync(ScriptedSessionSet.OneHistoryWithoutSteps);

	[TestMethod]
	public Task EveryShortSession_WithAStepThatIsCut() => PlayAllAsync(ScriptedSessionSet.CutSteps, shorterBy: 1);

	[TestMethod]
	public Task EveryShortSession_WithCallsDuringARun() => PlayAllAsync(ScriptedSessionSet.DuringARun, shorterBy: 2);

	private Task PlayAllAsync(ScriptedSessionSet set, int shorterBy = 0)
	{
		int length = Read(LengthVariable, DefaultLength) - shorterBy;
		return PlayAsync(set.CountOf(length), index => set.Create(index, length));
	}

	private static int Read(string variable, int fallback) =>
		int.TryParse(Environment.GetEnvironmentVariable(variable), out int set) ? set : fallback;

	private async Task PlayAsync(int count, Func<int, ScriptedSession> create)
	{
		Stopwatch clock = Stopwatch.StartNew();
		ConcurrentDictionary<string, int> brokenSeeds = new(StringComparer.Ordinal);

		await Parallel.ForAsync(
			0,
			count,
			TestContext.CancellationToken,

			async (seed, token) =>
			{
				if (await create(seed).PlayAsync() is { } broken)
					_ = brokenSeeds.AddOrUpdate(broken, seed, (_, other) => Math.Min(seed, other));
			}
		);

		TestContext.WriteLine($"{count} sessions in {clock.Elapsed.TotalSeconds:0.0} s.");

		if (brokenSeeds.IsEmpty)
			return;

		StringBuilder report = new();

		foreach ((string broken, int seed) in brokenSeeds.OrderBy(session => session.Value).Take(ReportedCount))
		{
			ScriptedSession shortest = await ScriptedSessionGenerator.ShrinkAsync(create(seed), broken);
			_ = report.Append(CultureInfo.InvariantCulture, $"\nSeed {seed}, {broken}: {shortest}\n");
		}

		Assert.Fail(report.ToString());
	}
}
