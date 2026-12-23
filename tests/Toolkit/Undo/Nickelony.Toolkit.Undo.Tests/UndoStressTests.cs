using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Lets many threads work on a few histories at once, as <see cref="StressTestHost"/> describes, for what the sessions of
/// <see cref="UndoSessionTests"/> cannot reach, whose calls come one after the other.
/// </summary>
/// <remarks>
/// The seeds are fixed, and the threads still meet in another order each time. The environment variable
/// <c>NICKELONY_UNDO_STRESS_MINUTES</c> lets the test go on for some minutes.
/// </remarks>
[TestClass]
public sealed class UndoStressTests
{
	private const string MinutesVariable = "NICKELONY_UNDO_STRESS_MINUTES";
	private const int DefaultCount = 40;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ManyThreadsAtOnce_LeaveListsThatFitTheDocument()
	{
		bool isLong = double.TryParse(Environment.GetEnvironmentVariable(MinutesVariable), CultureInfo.InvariantCulture, out double minutes);

		Stopwatch clock = Stopwatch.StartNew();
		int seed = 0;

		while (isLong ? clock.Elapsed.TotalMinutes < minutes : seed < DefaultCount)
		{
			seed++;

			using StressTestHost world = new(seed);
			IReadOnlyCollection<string> broken = await world.PlayAsync();

			Assert.IsEmpty(broken, $"Seed {seed}: {string.Join(Environment.NewLine, broken.Distinct().Take(5))}");
		}

		TestContext.WriteLine($"{seed} worlds in {clock.Elapsed.TotalSeconds:0.0} s.");
	}
}
