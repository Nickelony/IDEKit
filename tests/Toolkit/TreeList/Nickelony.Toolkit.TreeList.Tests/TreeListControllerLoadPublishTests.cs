namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Pins how many times the controller tells a view to read the rows while the folders that a reload expands answer one by one: the
/// answers that come together are one change, a lone answer is one change at once, and a slow folder holds nothing back for long.
/// </summary>
[TestClass]
public sealed class TreeListControllerLoadPublishTests
{
	private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(50.0);

	private sealed class Scene : IDisposable
	{
		private readonly FakeTimeProvider _clock = new();

		public Scene(int folderCount)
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
		using var scene = new Scene(folderCount: 50);

		Task[] expanding = scene.ExpandAll();
		int before = scene.Published;

		foreach (FakeNode folder in scene.Folders)
			scene.Source.Release(folder);

		await Task.WhenAll(expanding);

		Assert.AreEqual(50 * 3, scene.Controller.RowCount);
		Assert.AreEqual(1, scene.Published - before);
	}

	[TestMethod]
	public async Task ALoneFolder_IsPublishedAsSoonAsItAnswers()
	{
		using var scene = new Scene(folderCount: 3);

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(1, scene.Published - before);
		Assert.AreEqual(5, scene.Controller.RowCount);
	}

	[TestMethod]
	public async Task ASlowFolder_HoldsBackTheRowsOfTheOthersForTheDelayAndNoLonger()
	{
		using var scene = new Scene(folderCount: 3);

		Task[] expanding = scene.ExpandAll();
		int before = scene.Published;

		scene.Source.Release(scene.Folders[0]);
		scene.Source.Release(scene.Folders[1]);

		await Task.WhenAll(expanding[0], expanding[1]);

		Assert.AreEqual(0, scene.Published - before, "The third folder is still out.");
		Assert.AreEqual(3 + 4 + 1, scene.Controller.RowCount, "A read of the rows sees the answers already, and the loading row of the third folder.");

		scene.Advance(s_delay);
		await Task.Yield();

		Assert.AreEqual(1, scene.Published - before, "The delay publishes the answers without the third folder.");

		scene.Source.Release(scene.Folders[2]);
		await expanding[2];

		Assert.AreEqual(2, scene.Published - before);
		Assert.AreEqual(9, scene.Controller.RowCount);
	}

	[TestMethod]
	public async Task ALoadThatEndsWithoutAnAnswer_AfterAnswersThatChangedRows_PublishesThem()
	{
		using var scene = new Scene(folderCount: 2);

		Task[] expanding = scene.ExpandAll();
		int before = scene.Published;

		scene.Source.Release(scene.Folders[0]);
		await expanding[0];

		Assert.AreEqual(0, scene.Published - before, "The second folder is still out.");

		// The last load ends canceled, which changes no row, and the answers that waited for it are published then.
		scene.Source.Fail(scene.Folders[1], new OperationCanceledException());
		await expanding[1];

		Assert.AreEqual(1, scene.Published - before);
		Assert.AreEqual(2 + 2 + 1, scene.Controller.RowCount);
	}

	[TestMethod]
	public async Task AFailedLoad_IsPublishedWithTheAnswersAroundIt()
	{
		using var scene = new Scene(folderCount: 3);

		Task[] expanding = scene.ExpandAll();
		int before = scene.Published;

		scene.Source.Release(scene.Folders[0]);
		scene.Source.Fail(scene.Folders[1], new IOException("disk gone"));
		scene.Source.Release(scene.Folders[2]);

		await Task.WhenAll(expanding);

		Assert.AreEqual(1, scene.Published - before);
		Assert.AreEqual(TreeListRowKind.Error, scene.Controller.GetRows(4, 1)[0].Kind);
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfACollapsedFolder_HoldsBackNoOtherAnswer()
	{
		using var scene = new Scene(folderCount: 3);

		_ = scene.Controller.ExpandAsync("dir0");
		scene.Controller.Collapse("dir0");

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(1, scene.Published - before, "A lone load that answers is published at once.");
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderThatTheSourceDropped_HoldsBackNoOtherAnswer()
	{
		using var scene = new Scene(folderCount: 3);

		_ = scene.Controller.ExpandAsync("dir0");

		scene.Source.Roots.Remove(scene.Folders[0]);
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(1, scene.Published - before);
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderThatIsStillThere_StillHoldsBackTheOthersForTheDelay()
	{
		using var scene = new Scene(folderCount: 3);

		_ = scene.Controller.ExpandAsync("dir0");

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(0, scene.Published - before);

		scene.Advance(s_delay);
		await Task.Yield();

		Assert.AreEqual(1, scene.Published - before, "The delay bounds the wait for a load that never answers.");
	}

	[TestMethod]
	public async Task AnAnswerThatStartsAnotherLoadThatAnswersAtOnce_IsStillHeldWhileAThirdLoadIsOut()
	{
		using var scene = new Scene(folderCount: 3);

		// The first folder holds a folder whose children a cache answers at once.
		FakeNode inner = TreeListTestHost.Folder("inner", TreeListTestHost.File("inner-a.cs"));

		scene.Folders[0].Children.Insert(0, inner);
		scene.Source.Inline.Add("inner");

		Task opening = scene.Controller.ExpandAsync("dir0");
		scene.Source.Release(scene.Folders[0]);
		await opening;
		await scene.Controller.ExpandAsync("inner");

		// The folder reloads without the inner one, which leaves its expand state behind, and then with it, which expands it again inside the answer.
		scene.Folders[0].Children.Remove(inner);
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));
		scene.Source.ReleaseNewest(scene.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(-1, scene.Controller.FindRowIndex("inner-a.cs"), "The reload without the inner folder dropped its rows.");

		scene.Folders[0].Children.Insert(0, inner);

		_ = scene.Controller.ExpandAsync("dir2");
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		int before = scene.Published;

		scene.Source.ReleaseNewest(scene.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(0, scene.Published - before, "The third folder is still out.");
		Assert.IsTrue(scene.Controller.FindRowIndex("inner-a.cs") >= 0, "The inner folder expanded inside the answer.");

		scene.Source.Release(scene.Folders[2]);
		await Task.Yield();

		Assert.AreEqual(1, scene.Published - before);
	}

	[TestMethod]
	public async Task AnswersHeldBeforeASourceChange_ArePublishedOnceByTheChange_WhenItSettlesTheLastLoad()
	{
		using var scene = new Scene(folderCount: 3);

		FakeNode fresh = TreeListTestHost.Folder("fresh", TreeListTestHost.File("fresh-a.cs"));

		scene.Source.Inline.Add("fresh");

		// The folder that is still out goes with the change, and a folder whose expand state the controller kept comes back and loads at once.
		Task opening = scene.Controller.ExpandAsync("dir0");
		_ = scene.Controller.ExpandAsync("dir1");

		scene.Source.Roots.Add(fresh);
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>());
		await scene.Controller.ExpandAsync("fresh");

		scene.Source.Roots.Remove(fresh);
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		scene.Source.Release(scene.Folders[0]);
		await opening;

		scene.Source.Roots.Remove(scene.Folders[1]);
		scene.Source.Roots.Add(fresh);

		int before = scene.Published;

		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(1, scene.Published - before, "The change publishes once, and the settled load does not publish inside it.");
		Assert.IsTrue(scene.Controller.FindRowIndex("fresh-a.cs") >= 0);
	}

	[TestMethod]
	public async Task ASupersededLoadThatAnswers_LeavesTheNewerLoadOfTheSameFolderCounting()
	{
		using var scene = new Scene(folderCount: 2);

		_ = scene.Controller.ExpandAsync("dir0");

		// The first folder loads again, so its first load is superseded and the second one is out.
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		scene.Source.Release(scene.Folders[0]);
		await Task.Yield();

		Assert.AreEqual(0, scene.Published - before, "The reload of the first folder is still out, and the answer of the load before it ends nothing.");
	}

	[TestMethod]
	public async Task ALoadThatNeverAnswers_OfAFolderBelowACollapsedOne_HoldsBackNoOtherAnswer()
	{
		using var scene = new Scene(folderCount: 2);

		FakeNode sub = TreeListTestHost.Folder("sub", TreeListTestHost.File("sub-a.cs"));

		scene.Folders[0].Children.Insert(0, sub);

		Task opening = scene.Controller.ExpandAsync("dir0");
		scene.Source.Release(scene.Folders[0]);
		await opening;

		// The folder below never answers, and nobody can see it once the folder above is collapsed.
		_ = scene.Controller.ExpandAsync("sub");
		scene.Controller.Collapse("dir0");

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(1, scene.Published - before);
	}

	[TestMethod]
	public async Task ALoadOfTheFilterOfACollapsedFolder_ThatNeverAnswers_HoldsBackNothingOnceTheFolderIsForgotten()
	{
		using var scene = new Scene(folderCount: 2);

		scene.Source.FilterMatches.Add(new TreeListFilterMatch<string>("dir0-a.cs", ["dir0"]));

		// The search loads the folder above the match without expanding it, and that load never answers.
		scene.Controller.SetFilterText("a");
		await Task.Yield();
		await Task.Yield();

		Assert.AreEqual(1, scene.Source.LoadCount, "The filter started the load of the collapsed folder.");

		scene.Controller.ClearFilter();

		// The folder reloads while it is collapsed, which forgets its children and the load that nobody waits for.
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		Task expanding = scene.Controller.ExpandAsync("dir1");
		int before = scene.Published;

		scene.Source.Release(scene.Folders[1]);
		await expanding;

		Assert.AreEqual(1, scene.Published - before);
	}
}
