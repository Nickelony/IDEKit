namespace Nickelony.Toolkit.QuickPick.Tests;

/// <summary>Covers the in-memory recent store: it starts empty, returns what was saved, and keeps its own copy.</summary>
[TestClass]
public sealed class InMemoryQuickPickRecentStoreTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public async Task LoadAsync_OfANewStore_ReturnsAnEmptyDocument()
	{
		var store = new InMemoryQuickPickRecentStore();

		Assert.IsEmpty(await store.LoadAsync(Token));
	}

	[TestMethod]
	public async Task LoadAsync_AfterASave_ReturnsTheKeysOfEachMode()
	{
		var store = new InMemoryQuickPickRecentStore();

		bool saved = await store.SaveAsync(
			new Dictionary<string, IReadOnlyList<string>> { [">"] = ["b", "a"], ["@"] = ["x"] },
			Token
		);

		IReadOnlyDictionary<string, IReadOnlyList<string>> loaded = await store.LoadAsync(Token);

		Assert.IsTrue(saved);
		CollectionAssert.AreEqual(new[] { "b", "a" }, loaded[">"].ToArray());
		CollectionAssert.AreEqual(new[] { "x" }, loaded["@"].ToArray());
	}

	[TestMethod]
	public async Task SaveAsync_KeepsACopy_SoALaterChangeOfTheDocumentIsNotSeen()
	{
		var store = new InMemoryQuickPickRecentStore();
		var keys = new List<string> { "a" };
		var document = new Dictionary<string, IReadOnlyList<string>> { [">"] = keys };

		await store.SaveAsync(document, Token);
		keys.Add("b");
		document[">"] = ["z"];

		CollectionAssert.AreEqual(new[] { "a" }, (await store.LoadAsync(Token))[">"].ToArray());
	}

	[TestMethod]
	public async Task SaveAsync_ReplacesTheWholeDocument()
	{
		var store = new InMemoryQuickPickRecentStore();

		await store.SaveAsync(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["a"] }, Token);
		await store.SaveAsync(new Dictionary<string, IReadOnlyList<string>> { ["@"] = ["b"] }, Token);

		IReadOnlyDictionary<string, IReadOnlyList<string>> loaded = await store.LoadAsync(Token);

		Assert.HasCount(1, loaded);
		Assert.IsTrue(loaded.ContainsKey("@"));
	}

	[TestMethod]
	public async Task SaveAsync_OfNoDocument_Throws() =>
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new InMemoryQuickPickRecentStore().SaveAsync(null!, Token));

	[TestMethod]
	public async Task SaveAsync_WithACanceledToken_ReturnsACanceledTaskAndKeepsTheOldDocument()
	{
		var store = new InMemoryQuickPickRecentStore();

		await store.SaveAsync(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["a"] }, Token);

		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		await Assert.ThrowsAsync<TaskCanceledException>(() =>
			store.SaveAsync(new Dictionary<string, IReadOnlyList<string>> { [">"] = ["z"] }, canceled.Token)
		);

		CollectionAssert.AreEqual(new[] { "a" }, (await store.LoadAsync(Token))[">"].ToArray());
	}
}
