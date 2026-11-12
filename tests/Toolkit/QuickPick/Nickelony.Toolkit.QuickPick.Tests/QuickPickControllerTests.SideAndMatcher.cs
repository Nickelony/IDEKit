using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick.Tests;

public sealed partial class QuickPickControllerTests
{
	[TestMethod]
	public void AcceptAsync_WithoutTheSideFlag_PassesFalseToTheProvider()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "a");
		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		host.Accept();

		Assert.IsFalse(provider.AcceptRequests[0].OpensToSide);
	}

	[TestMethod]
	public void AcceptAsync_OpensToSide_PassesTheFlagToTheProvider()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "a");
		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();

		Task<bool> accept = host.Controller.AcceptAsync(opensToSide: true);
		host.Dispatcher.PumpUntil(() => accept.IsCompleted);

		Assert.IsTrue(accept.Result);
		Assert.IsTrue(provider.AcceptRequests[0].OpensToSide);
	}

	[TestMethod]
	public void RequestRefresh_FromAPoolThread_RunsTheQueryAgainOnTheDispatcherThread()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "a", "b");
		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		provider.Items.Add(ScriptedQuickPickProvider.Item("c"));

		Task.Run(host.Controller.RequestRefresh).Wait();
		host.Dispatcher.PumpUntil(() => host.Keys.Contains("c"));

		Assert.AreSequenceEqual(["a", "b", "c"], host.Keys);
		Assert.AreEqual(host.Dispatcher.OwnerThreadId, provider.RequestThreadIds[^1]);
	}

	[TestMethod]
	public void RequestRefresh_ManyCallsBeforeTheDispatcherPumps_RunTheQueryAgainOnce()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "a", "b");
		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		host.Dispatcher.PumpUntilIdle();

		int before = provider.Requests.Count;

		provider.Items.Add(ScriptedQuickPickProvider.Item("c"));

		Task.WaitAll([.. Enumerable.Range(0, 20).Select(_ => Task.Run(host.Controller.RequestRefresh))]);
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(before + 1, provider.Requests.Count);
		Assert.AreSequenceEqual(["a", "b", "c"], host.Keys);

		// A request that arrives after the refresh ran asks for another one.
		provider.Items.Add(ScriptedQuickPickProvider.Item("d"));

		Task.Run(host.Controller.RequestRefresh).Wait();
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(before + 2, provider.Requests.Count);
		Assert.Contains("d", host.Keys);
	}

	[TestMethod]
	public void RequestRefresh_AfterDisposal_DoesNothing()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "a");
		using var host = new QuickPickTestHost(provider);

		host.Controller.Open();
		host.Controller.Dispose();

		Task.Run(host.Controller.RequestRefresh).Wait();
		host.Dispatcher.PumpUntilIdle();

		Assert.HasCount(1, provider.Requests);
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public void CreateMatcher_ASuppliedMatcher_RanksTheItems()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha", "beta", "gamma");
		using var host = new QuickPickTestHost(provider);

		QuickPickControllerOptions options = QuickPickControllerOptions.Default with
		{
			CreateMatcher = (query, _) => new ReverseLengthMatcher(query),
		};

		host.CreateController(options);
		host.Open();
		host.Type("a");

		// The supplied matcher scores by the length of the label, so the shorter beta comes last.
		Assert.AreSequenceEqual(["alpha", "gamma", "beta"], host.Labels);
	}

	[TestMethod]
	public void CreateMatcher_ReturningNull_ReportsAFailedQuery()
	{
		ScriptedQuickPickProvider provider = ProviderOf("", "alpha");
		using var host = new QuickPickTestHost(provider);

		host.CreateController(QuickPickControllerOptions.Default with { CreateMatcher = (_, _) => null! });
		host.Controller.Open();
		host.Dispatcher.PumpUntil(() => host.Faults.Count > 0);

		Assert.HasCount(1, host.Faults);
		Assert.IsInstanceOfType<InvalidOperationException>(host.Faults[0]);
	}

	// Scores an item by its length, so a longer label ranks higher, and highlights nothing.
	private sealed class ReverseLengthMatcher(string query) : IFuzzyMatcher
	{
		public bool IsEmpty => query.Length == 0;

		public int Score(string label, string? description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent)
		{
			bool matches = label.Contains(query, StringComparison.OrdinalIgnoreCase);

			kind = matches ? FuzzyMatchKind.Label : FuzzyMatchKind.None;
			extent = matches ? new FuzzyMatchExtent(label: new MatchRange(0, 1), description: default) : default;

			return matches ? label.Length : 0;
		}

		public bool TryMatch(string label, string? description, out FuzzyMatch match)
		{
			int score = Score(label, description, out FuzzyMatchKind kind, extent: out _);

			match = score == 0 ? default : new FuzzyMatch(score, kind, labelRanges: [new MatchRange(0, 1)], descriptionRanges: []);

			return score != 0;
		}
	}
}
