using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Plays random sessions of several authors and compares the document with a replay of the changes that are done, as
/// <see cref="SessionTestHost"/> describes, and random sessions of one author beside two plain lists.
/// </summary>
/// <remarks>
/// The seeds are fixed, so every run plays the same sessions. The environment variable <c>NICKELONY_UNDO_SESSIONS</c>
/// sets another number of them.
/// </remarks>
[TestClass]
public sealed class UndoSessionTests
{
	private const string CountVariable = "NICKELONY_UNDO_SESSIONS";
	private const int DefaultCount = 10_000;

	// One defect often breaks several properties, and the shortest sessions of the first few seeds show it.
	private const int ReportedCount = 5;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public Task SessionsOfSeveralAuthors_KeepTheDocumentThatTheDoneChangesLeave() =>
		PlayAsync(ScriptedSessionGenerator.Create);

	[TestMethod]
	public Task SessionsOfOneAuthorWithoutPlaces_SeeTwoPlainLists() =>
		PlayAsync(ScriptedSessionGenerator.CreateForOneAuthor);

	private async Task PlayAsync(Func<int, ScriptedSession> create)
	{
		int count = int.TryParse(Environment.GetEnvironmentVariable(CountVariable), out int set) ? set : DefaultCount;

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
