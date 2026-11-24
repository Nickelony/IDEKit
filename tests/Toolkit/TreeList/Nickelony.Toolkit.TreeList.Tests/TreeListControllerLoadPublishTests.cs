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
	public async Task AnAnswerThatChangesNoRow_AfterAnswersThatDid_PublishesThem()
	{
		using var scene = new Scene(folderCount: 2);

		Task[] expanding = scene.ExpandAll();

		// The first folder loads again, so its first load is superseded and answers last.
		scene.Source.RaiseChanged(new ItemsChangedEventArgs<string>("dir0"));

		int before = scene.Published;

		scene.Source.ReleaseNewest(scene.Folders[0]);
		scene.Source.Release(scene.Folders[1]);
		await expanding[1];

		Assert.AreEqual(0, scene.Published - before, "The superseded load of the first folder is still out.");

		scene.Source.Release(scene.Folders[0]);
		await expanding[0];

		Assert.AreEqual(1, scene.Published - before);
		Assert.AreEqual(2 + 4, scene.Controller.RowCount);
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
}
