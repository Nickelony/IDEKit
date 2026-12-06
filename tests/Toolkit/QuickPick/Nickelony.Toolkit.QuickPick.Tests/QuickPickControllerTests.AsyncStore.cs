namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>
/// Covers the controller over a recent store that answers later: the waiting first query, the coalesced saves
/// and the disposal.
/// </summary>
public sealed partial class QuickPickControllerTests
{
	[TestMethod]
	public void Open_TheStoreLoadsLater_TheFirstQueryWaitsAndPassesTheLoadedKeys()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a", "b");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["b"] });
		store.HoldLoad();

		using var host = new QuickPickTestHost(provider);

		host.CreateController(recentStore: store).Open(">");
		host.Dispatcher.PumpUntilIdle();

		Assert.IsEmpty(provider.Requests, "The query waits for the store.");

		store.ReleaseLoad();
		host.Dispatcher.PumpUntil(() => host.Controller.State.Rows.Count > 0);

		Assert.AreSequenceEqual(["b"], [.. provider.Requests[0].RecentKeys]);
		Assert.AreSequenceEqual(["--recently used--", "b", "a"], host.RowTexts);
	}

	[TestMethod]
	public void Open_AModeWithoutARecentGroupWhileTheStoreLoads_QueriesAtOnce()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a");
		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		store.HoldLoad();

		using var host = new QuickPickTestHost(provider);

		host.CreateController(recentStore: store).Open(">");
		host.Dispatcher.PumpUntil(() => host.Controller.State.Rows.Count > 0);

		Assert.AreSequenceEqual(["a"], host.Keys);
	}

	[TestMethod]
	public void Open_TheTextChangesWhileTheStoreLoads_AnswersOnlyTheNewestText()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "alpha", "beta");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		store.HoldLoad();

		using var host = new QuickPickTestHost(provider);
		QuickPickController controller = host.CreateController(recentStore: store);

		controller.Open(">");
		controller.SetText(">be");
		host.PassDebounce();
		host.Dispatcher.PumpUntilIdle();

		store.ReleaseLoad();
		host.Dispatcher.PumpUntil(() => host.Controller.State.Rows.Count > 0);

		Assert.AreSequenceEqual(["be"], [.. provider.Requests.Select(request => request.Query)]);
	}

	[TestMethod]
	public void Accept_TheStoreSavesSlowly_DoesNotWaitForTheSaveAndSavesTheNewestDocumentOnce()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a", "b", "c");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		using var host = new QuickPickTestHost(provider);

		QuickPickController controller = host.CreateController(recentStore: store);

		store.HoldSaves();

		foreach (string key in new[] { "a", "b", "c" })
		{
			controller.Open(">");
			controller.SetActiveRow(ActiveRowOf(controller, key));

			Assert.IsTrue(host.Accept(), "The accept ends before the save does.");
		}

		Assert.AreEqual(1, store.SaveCalls, "One save runs at a time.");

		store.ReleaseSave();
		host.Dispatcher.PumpUntil(() => store.SaveCalls == 2);
		store.ReleaseSave();
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(2, store.SaveCalls, "The accepts that arrived during the first save share the second.");
		Assert.AreSequenceEqual(["a"], [.. store.Snapshots[0][">"]]);
		Assert.AreSequenceEqual(["c", "b", "a"], [.. store.Snapshots[1][">"]]);
	}

	[TestMethod]
	public void RecentTracker_AKeyRecordedBeforeTheLoadEnds_SavesAfterTheLoadAndKeepsTheStoredKeys()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a", "b");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["b"] });
		using var host = new QuickPickTestHost(provider);

		store.HoldLoad();

		using var tracker = new QuickPickRecentTracker(store, maxItems: 20, reportFault: host.Faults.Add);

		tracker.Record(">", "a");
		host.Dispatcher.PumpUntilIdle();

		Assert.AreEqual(0, store.SaveCalls, "No save runs before the load ends, so the stored keys are not replaced.");

		store.ReleaseLoad();
		host.Dispatcher.PumpUntil(() => store.SaveCalls == 1);

		Assert.AreSequenceEqual(["a", "b"], [.. store.Snapshots[0][">"]]);
		Assert.AreSequenceEqual(["a", "b"], [.. tracker.GetRecentKeys(">")]);
	}

	[TestMethod]
	public void Dispose_WhileTheStoreLoads_CancelsTheLoadWithoutAFault()
	{
		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		store.HoldLoad();

		using var host = new QuickPickTestHost(ProviderOf(">", "a"));

		host.CreateController(recentStore: store).Dispose();
		host.Dispatcher.PumpUntilIdle();

		Assert.IsTrue(store.LoadToken.IsCancellationRequested);
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public void Dispose_WhileTheStoreSaves_LetsTheSaveFinishWithoutAFault()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		using var host = new QuickPickTestHost(provider);

		QuickPickController controller = host.CreateController(recentStore: store);

		store.HoldSaves();
		controller.Open(">");
		Assert.IsTrue(host.Accept());

		controller.Dispose();
		store.ReleaseSave();
		host.Dispatcher.PumpUntilIdle();

		Assert.AreSequenceEqual(["a"], [.. store.Snapshots.Single()[">"]]);
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public void Dispose_WhileASaveRunsAndAnotherAcceptWaits_SavesTheNewestDocumentAfterwards()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a", "b");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>());
		using var host = new QuickPickTestHost(provider);

		QuickPickController controller = host.CreateController(recentStore: store);

		store.HoldSaves();

		foreach (string key in new[] { "a", "b" })
		{
			controller.Open(">");
			controller.SetActiveRow(ActiveRowOf(controller, key));
			Assert.IsTrue(host.Accept());
		}

		controller.Dispose();
		store.ReleaseSave();
		host.Dispatcher.PumpUntil(() => store.SaveCalls == 2);
		store.ReleaseSave();
		host.Dispatcher.PumpUntilIdle();

		Assert.AreSequenceEqual(["b", "a"], [.. store.Snapshots[1][">"]]);
	}

	[TestMethod]
	public void Accept_TheStoreCannotReadItsDocument_ReportsTheFaultAndNeverSavesOverIt()
	{
		ScriptedQuickPickProvider provider = ProviderOf(">", "a", "b");
		provider.RecentGroup = new QuickPickGroup("recent", "recently used");

		var store = new GatedRecentStore(new Dictionary<string, IReadOnlyList<string>>())
		{
			LoadFailure = new InvalidDataException("not a recent-items document"),
		};

		using var host = new QuickPickTestHost(provider);

		QuickPickController controller = host.CreateController(recentStore: store);

		controller.Open(">");
		controller.SetActiveRow(ActiveRowOf(controller, "b"));

		Assert.IsTrue(host.Accept());
		host.Dispatcher.PumpUntilIdle();

		Assert.IsInstanceOfType<InvalidDataException>(host.Faults.Single());
		Assert.AreEqual(0, store.SaveCalls, "The save would replace the document that could not be read.");

		controller.Open(">");

		Assert.AreSequenceEqual(["--recently used--", "b", "a"], host.RowTexts, "The keys stay in memory for the session.");
	}

	/// <summary>
	/// A store whose load and saves complete only when the test releases them, and whose load honors the token
	/// of the controller.
	/// </summary>
	private sealed class GatedRecentStore(IReadOnlyDictionary<string, IReadOnlyList<string>> document) : IQuickPickRecentStore
	{
		private readonly Queue<TaskCompletionSource> _heldSaves = new();

		private TaskCompletionSource? _loadGate;
		private bool _holdSaves;

		public int SaveCalls { get; private set; }

		public List<IReadOnlyDictionary<string, IReadOnlyList<string>>> Snapshots { get; } = [];

		public CancellationToken LoadToken { get; private set; }

		public Exception? LoadFailure { get; init; }

		public void HoldLoad() => _loadGate = new TaskCompletionSource();

		public void ReleaseLoad() => _loadGate!.SetResult();

		public void HoldSaves() => _holdSaves = true;

		public void ReleaseSave() => _heldSaves.Dequeue().SetResult();

		public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken)
		{
			LoadToken = cancellationToken;

			if (LoadFailure is { } failure)
				throw failure;

			if (_loadGate is not null)
				await _loadGate.Task.WaitAsync(cancellationToken);

			return document;
		}

		public async Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken)
		{
			SaveCalls++;

			if (_holdSaves)
			{
				var gate = new TaskCompletionSource();
				_heldSaves.Enqueue(gate);

				await gate.Task;
			}

			Snapshots.Add(keysByPrefix);

			return true;
		}
	}
}
