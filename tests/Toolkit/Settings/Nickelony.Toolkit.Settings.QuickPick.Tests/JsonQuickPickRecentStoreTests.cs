using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.Settings.QuickPick.Tests;

/// <summary>Covers the recent-items store over a settings file: a controller that persists through it, and the rejected-file rule.</summary>
[TestClass]
public sealed class JsonQuickPickRecentStoreTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static ScriptedQuickPickProvider ProviderOf(params string[] keys)
	{
		var provider = new ScriptedQuickPickProvider(">", "Mode") { RecentGroup = new QuickPickGroup("recent", "recently used") };

		provider.Items.AddRange(keys.Select(key => ScriptedQuickPickProvider.Item(key)));

		return provider;
	}

	private static void AcceptKey(QuickPickTestHost host, QuickPickController controller, string key)
	{
		controller.Open(">");
		host.Dispatcher.PumpUntil(() => controller.State.Rows.Any(row => row.Item?.Key == key));
		controller.SetActiveRow(controller.State.Rows.ToList().FindIndex(row => row.Item?.Key == key));

		Assert.IsTrue(host.Accept());
	}

	[TestMethod]
	public async Task AControllerOverTheStore_KeepsTheAcceptedItemsForTheNextRun()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("recents.json");

		using (var host = new QuickPickTestHost(ProviderOf("a", "b", "c")))
		{
			QuickPickController controller = host.CreateController(recentStore: JsonQuickPickRecentStore.Create(path));

			AcceptKey(host, controller, "a");
			AcceptKey(host, controller, "c");

			host.Dispatcher.PumpUntil(() => File.Exists(path) && File.ReadAllText(path).Contains("\"c\"", StringComparison.Ordinal));
		}

		IReadOnlyDictionary<string, IReadOnlyList<string>> kept = await JsonQuickPickRecentStore.Create(path).LoadAsync(Token);

		Assert.AreEqual(1, kept.Count);
		Assert.AreSequenceEqual(["c", "a"], [.. kept[">"]]);
	}

	[TestMethod]
	public async Task LoadAsync_OfADamagedFile_ReturnsNoItemsAndSaveRefusesToOverwriteIt()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("recents.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonQuickPickRecentStore store = JsonQuickPickRecentStore.Create(path);

		IReadOnlyDictionary<string, IReadOnlyList<string>> loaded = await store.LoadAsync(Token);
		bool saved = await store.SaveAsync(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["a"] }, Token);

		Assert.IsEmpty(loaded);
		Assert.IsFalse(saved);
		Assert.IsNotNull(store.RejectionReason);
		Assert.AreEqual("{ not json", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task LoadAsync_OfAMissingFile_ReturnsNoItems()
	{
		using var temp = new TemporaryDirectory();

		IReadOnlyDictionary<string, IReadOnlyList<string>> loaded = await JsonQuickPickRecentStore.Create(temp.GetFilePath("recents.json")).LoadAsync(Token);

		Assert.IsEmpty(loaded);
	}

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_ThrowsOperationCanceled()
	{
		using var temp = new TemporaryDirectory();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();
		JsonQuickPickRecentStore store = JsonQuickPickRecentStore.Create(temp.GetFilePath("recents.json"));

		await Assert.ThrowsAsync<OperationCanceledException>(() => store.SaveAsync(new Dictionary<string, IReadOnlyList<string>>(), canceled.Token));
	}

	[TestMethod]
	public void Constructor_WithoutAStore_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new JsonQuickPickRecentStore(null!));
}
