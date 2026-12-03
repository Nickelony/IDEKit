namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Pins how many times the controller tells a view to read the rows while the folders that a reload expands answer one by one: the
/// answers that come together are one change, a lone answer is one change at once, and a slow folder holds nothing back for long.
/// </summary>
[TestClass]
public sealed class TreeListControllerLoadPublishTests
{
	private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(50.0);

	private sealed class TestHost : IDisposable
	{
		private readonly FakeTimeProvider _clock = new();

		public TestHost(int folderCount)
		{
			Folders =
			[
				.. Enumerable
					.Range(0, folderCount)
					.Select(index =>
						TreeListTestHost.Folder($"dir{index}", TreeListTestHost.File($"dir{index}-a.cs"), TreeListTestHost.File($"dir{index}-b.cs"))
					),
			];

			Source = new GatedTreeListSource(Folders);

			Controller = new TreeListController<FakeNode, string>(
				Source,
				new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
				dispatcher: new SynchronizationContextDispatcher(_clock)
			);

			Controller.StateChanged += (_, _) => Published++;
		}

		public List<FakeNode> Folders { get; }

		public GatedTreeListSource Source { get; }

		public TreeListController<FakeNode, string> Controller { get; }

		public int Published { get; private set; }

		public Task[] ExpandAll() => [.. Folders.Select(folder => Controller.ExpandAsync(folder.Name))];

		public void Advance(TimeSpan delta) => _clock.Advance(delta);

		public void Dispose() => Controller.Dispose();
	}

	[TestMethod]
	public async Task FoldersThatAnswerTogether_AreOneChangeOfTheRows()
	{
		using var host = new TestHost(folderCount: 50);

		Task[] expanding = host.ExpandAll();
		int before = host.Published;

		foreach (FakeNode folder in host.Folders)
			host.Source.Release(folder);

		await Task.WhenAll(expanding);

		Assert.AreEqual(50 * 3, host.Controller.RowCount);
		Assert.AreEqual(1, host.Published - before);
	}

	[TestMethod]
	public async Task ALoneFolder_IsPublishedAsSoonAsItAnswers()
	{
		using var host = new TestHost(folderCount: 3);

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(1, host.Published - before);
		Assert.AreEqual(5, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task ASlowFolder_HoldsBackTheRowsOfTheOthersForTheDelayAndNoLonger()
	{
		using var host = new TestHost(folderCount: 3);

		Task[] expanding = host.ExpandAll();
		int before = host.Published;

		host.Source.Release(host.Folders[0]);
		host.Source.Release(host.Folders[1]);

		await Task.WhenAll(expanding[0], expanding[1]);

		Assert.AreEqual(0, host.Published - before, "The third folder is still out.");
		Assert.AreEqual(3 + 4 + 1, host.Controller.RowCount, "A read of the rows sees the answers already, and the loading row of the third folder.");

		host.Advance(s_delay);
		await Task.Yield();

		Assert.AreEqual(1, host.Published - before, "The delay publishes the answers without the third folder.");

		host.Source.Release(host.Folders[2]);
		await expanding[2];

		Assert.AreEqual(2, host.Published - before);
		Assert.AreEqual(9, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task ALoadThatEndsWithoutAnAnswer_AfterAnswersThatChangedRows_PublishesThem()
	{
		using var host = new TestHost(folderCount: 2);

		Task[] expanding = host.ExpandAll();
		int before = host.Published;

		host.Source.Release(host.Folders[0]);
		await expanding[0];

		Assert.AreEqual(0, host.Published - before, "The second folder is still out.");

		// The last load ends canceled, which changes no row, and the answers that waited for it are published then.
		host.Source.Fail(host.Folders[1], new OperationCanceledException());
		await expanding[1];

		Assert.AreEqual(1, host.Published - before);
		Assert.AreEqual(2 + 2 + 1, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task AFailedLoad_IsPublishedWithTheAnswersAroundIt()
	{
		using var host = new TestHost(folderCount: 3);

		Task[] expanding = host.ExpandAll();
		int before = host.Published;

		host.Source.Release(host.Folders[0]);
		host.Source.Fail(host.Folders[1], new IOException("disk gone"));
		host.Source.Release(host.Folders[2]);

		await Task.WhenAll(expanding);

		Assert.AreEqual(1, host.Published - before);
		Assert.AreEqual(TreeListRowKind.Error, host.Controller.GetRows(4, 1)[0].Kind);
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfACollapsedFolder_HoldsBackNoOtherAnswer()
	{
		using var host = new TestHost(folderCount: 3);

		_ = host.Controller.ExpandAsync("dir0");
		host.Controller.Collapse("dir0");

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(1, host.Published - before, "A lone load that answers is published at once.");
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderThatTheSourceDropped_HoldsBackNoOtherAnswer()
	{
		using var host = new TestHost(folderCount: 3);

		_ = host.Controller.ExpandAsync("dir0");

		host.Source.Roots.Remove(host.Folders[0]);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(1, host.Published - before);
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderThatIsStillThere_StillHoldsBackTheOthersForTheDelay()
	{
		using var host = new TestHost(folderCount: 3);

		_ = host.Controller.ExpandAsync("dir0");

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(0, host.Published - before);

		host.Advance(s_delay);
		await Task.Yield();

		Assert.AreEqual(1, host.Published - before, "The delay bounds the wait for a load that never answers.");
	}

	[TestMethod]
	public async Task AnAnswerThatStartsAnotherLoadThatAnswersAtOnce_IsStillHeldWhileAThirdLoadIsOut()
	{
		using var host = new TestHost(folderCount: 3);

		// The first folder holds a folder whose children a cache answers at once.
		FakeNode inner = TreeListTestHost.Folder("inner", TreeListTestHost.File("inner-a.cs"));

		host.Folders[0].Children.Insert(0, inner);
		host.Source.Inline.Add("inner");

		Task opening = host.Controller.ExpandAsync("dir0");
		host.Source.Release(host.Folders[0]);
		await opening;
		await host.Controller.ExpandAsync("inner");

		// The folder reloads without the inner one, which leaves its expand state behind, and then with it, which expands it again inside the answer.
		host.Folders[0].Children.Remove(inner);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));
		host.Source.ReleaseNewest(host.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(-1, host.Controller.FindRowIndex("inner-a.cs"), "The reload without the inner folder dropped its rows.");

		host.Folders[0].Children.Insert(0, inner);

		_ = host.Controller.ExpandAsync("dir2");
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		int before = host.Published;

		host.Source.ReleaseNewest(host.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(0, host.Published - before, "The third folder is still out.");
		Assert.IsTrue(host.Controller.FindRowIndex("inner-a.cs") >= 0, "The inner folder expanded inside the answer.");

		host.Source.Release(host.Folders[2]);
		await Task.Yield();

		Assert.AreEqual(1, host.Published - before);
	}

	[TestMethod]
	public async Task AnswersHeldBeforeASourceChange_ArePublishedOnceByTheChange_WhenItSettlesTheLastLoad()
	{
		using var host = new TestHost(folderCount: 3);

		FakeNode fresh = TreeListTestHost.Folder("fresh", TreeListTestHost.File("fresh-a.cs"));

		host.Source.Inline.Add("fresh");

		// The folder that is still out goes with the change, and a folder whose expand state the controller kept comes back and loads at once.
		Task opening = host.Controller.ExpandAsync("dir0");
		_ = host.Controller.ExpandAsync("dir1");

		host.Source.Roots.Add(fresh);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());
		await host.Controller.ExpandAsync("fresh");

		host.Source.Roots.Remove(fresh);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		host.Source.Release(host.Folders[0]);
		await opening;

		host.Source.Roots.Remove(host.Folders[1]);
		host.Source.Roots.Add(fresh);

		int before = host.Published;

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(1, host.Published - before, "The change publishes once, and the settled load does not publish inside it.");
		Assert.IsTrue(host.Controller.FindRowIndex("fresh-a.cs") >= 0);
	}

	[TestMethod]
	public async Task ASupersededLoadThatAnswers_LeavesTheNewerLoadOfTheSameFolderCounting()
	{
		using var host = new TestHost(folderCount: 2);

		_ = host.Controller.ExpandAsync("dir0");

		// The first folder loads again, so its first load is superseded and the second one is out.
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		host.Source.Release(host.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(0, host.Published - before, "The reload of the first folder is still out, and the answer of the load before it ends nothing.");
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderBelowACollapsedOne_HoldsBackNoOtherAnswer()
	{
		using var host = new TestHost(folderCount: 2);

		FakeNode sub = TreeListTestHost.Folder("sub", TreeListTestHost.File("sub-a.cs"));

		host.Folders[0].Children.Insert(0, sub);

		Task opening = host.Controller.ExpandAsync("dir0");
		host.Source.Release(host.Folders[0]);
		await opening;

		// The folder below never answers, and nobody can see it once the folder above is collapsed.
		_ = host.Controller.ExpandAsync("sub");
		host.Controller.Collapse("dir0");

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(1, host.Published - before);
	}

	[TestMethod]
	public async Task ALoadOfTheFilterOfACollapsedFolder_ThatNeverAnswers_HoldsBackNothingOnceTheFolderIsForgotten()
	{
		using var host = new TestHost(folderCount: 2);

		host.Source.FilterMatches.Add(new TreeListFilterMatch<string>("dir0-a.cs", ["dir0"]));

		// The search loads the folder above the match without expanding it, and that load never answers.
		host.Controller.SetFilterText("a");
		await Task.Yield();
		await Task.Yield();

		Assert.AreEqual(1, host.Source.LoadCount, "The filter started the load of the collapsed folder.");

		host.Controller.ClearFilter();

		// The folder reloads while it is collapsed, which forgets its children and the load that nobody waits for.
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		Task expanding = host.Controller.ExpandAsync("dir1");
		int before = host.Published;

		host.Source.Release(host.Folders[1]);
		await expanding;

		Assert.AreEqual(1, host.Published - before);
	}
}
