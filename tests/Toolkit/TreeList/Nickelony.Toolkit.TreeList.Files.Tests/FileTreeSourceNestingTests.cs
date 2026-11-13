namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreeSourceNestingTests
{
	private static readonly FileNestingPolicy s_nesting = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

	private static readonly FileTreeSourceOptions s_options = FileTreeSourceOptions.Default with { CompactFolders = false, Nesting = s_nesting };

	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileTreeSource CreateSource(FileTreeSourceOptions? options = null) => new(_tree.Root, _tree, options ?? s_options);

	private static string[] Names(IEnumerable<FileTreeItem> items) => [.. items.Select(item => item.Name)];

	[TestMethod]
	public void GetRoots_ListsANestedFileOnlyUnderItsParent()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Index.razor");

		using FileTreeSource source = CreateSource();

		IReadOnlyList<FileTreeItem> roots = source.GetRoots();

		CollectionAssert.AreEqual(new[] { "Counter.razor", "Index.razor" }, Names(roots));
		CollectionAssert.AreEqual(new[] { "Counter.razor.cs" }, Names(roots[0].NestedItems));

		Assert.IsEmpty(roots[1].NestedItems);
	}

	[TestMethod]
	public void GetRoots_WithoutANestingPolicy_ListsEveryFile()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		CollectionAssert.AreEqual(new[] { "Counter.razor", "Counter.razor.cs" }, Names(source.GetRoots()));
		Assert.IsFalse(source.HasChildren(source.GetRoots()[0]));
	}

	[TestMethod]
	public void ANestedItem_IsAFileThatNothingNestsUnder()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		FileTreeItem nested = source.GetRoots()[0].NestedItems.Single();

		Assert.AreEqual(_tree.PathOf("Counter.razor.cs"), nested.Path);
		Assert.IsFalse(nested.IsDirectory);
		Assert.IsFalse(source.HasChildren(nested));
	}

	[TestMethod]
	public void TheNestedFiles_FollowTheOrderOfTheFolder()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.js");
		_ = _tree.AddFile("Counter.razor.css");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		CollectionAssert.AreEqual(new[] { "Counter.razor.cs", "Counter.razor.css", "Counter.razor.js" }, Names(source.GetRoots()[0].NestedItems));
	}

	[TestMethod]
	public void AFileWithNestedFiles_HasChildrenThatComeWithoutAWait()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		FileTreeItem parent = source.GetRoots()[0];

		Assert.IsTrue(source.HasChildren(parent));
		Assert.IsTrue(source.TryGetChildren(parent, out IReadOnlyList<FileTreeItem> children));

		CollectionAssert.AreEqual(new[] { "Counter.razor.cs" }, Names(children));
	}

	[TestMethod]
	public async Task GetChildrenAsync_OfAFile_IsItsNestedFiles()
	{
		_ = _tree.AddFile("Counter.razor");
		_ = _tree.AddFile("Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		IReadOnlyList<FileTreeItem> children = await source.GetChildrenAsync(source.GetRoots()[0], CancellationToken.None);

		CollectionAssert.AreEqual(new[] { "Counter.razor.cs" }, Names(children));
	}

	[TestMethod]
	public async Task NestedFiles_AreFoundInTheFolderOfAnExpandedFolder()
	{
		_ = _tree.AddFile("pages/Counter.razor");
		_ = _tree.AddFile("pages/Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		IReadOnlyList<FileTreeItem> children = await source.GetChildrenAsync(source.GetRoots()[0], CancellationToken.None);

		CollectionAssert.AreEqual(new[] { "Counter.razor" }, Names(children));
		CollectionAssert.AreEqual(new[] { "Counter.razor.cs" }, Names(children[0].NestedItems));
	}

	[TestMethod]
	public void AFolderNeverNests()
	{
		_ = _tree.AddFolder("Counter.razor.cs");
		_ = _tree.AddFile("Counter.razor");

		using FileTreeSource source = CreateSource();

		CollectionAssert.AreEqual(new[] { "Counter.razor.cs", "Counter.razor" }, Names(source.GetRoots()));
	}

	[TestMethod]
	public void GetAncestorKeys_OfANestedFile_EndsWithItsParentFile()
	{
		_ = _tree.AddFile("pages/Counter.razor");
		string nested = _tree.AddFile("pages/Counter.razor.cs");

		using FileTreeSource source = CreateSource();

		CollectionAssert.AreEqual(new[] { _tree.PathOf("pages"), _tree.PathOf("pages/Counter.razor") }, source.GetAncestorKeys(nested).ToArray());
	}

	[TestMethod]
	public void GetAncestorKeys_OfAFileThatNestsUnderNothing_NamesTheFoldersOnly()
	{
		_ = _tree.AddFile("pages/Counter.razor.cs");
		string index = _tree.AddFile("pages/Index.razor");

		using FileTreeSource source = CreateSource();

		CollectionAssert.AreEqual(new[] { _tree.PathOf("pages") }, source.GetAncestorKeys(index).ToArray());
		CollectionAssert.AreEqual(new[] { _tree.PathOf("pages") }, source.GetAncestorKeys(_tree.PathOf("pages/Counter.razor.cs")).ToArray());
	}

	[TestMethod]
	public void GetAncestorKeys_WithoutANestingPolicy_ReadsNoFolder()
	{
		_ = _tree.AddFile("pages/Counter.razor");
		string nested = _tree.AddFile("pages/Counter.razor.cs");

		using FileTreeSource source = CreateSource(FileTreeSourceOptions.Default with { CompactFolders = false });

		int reads = _tree.ReadCount;

		CollectionAssert.AreEqual(new[] { _tree.PathOf("pages") }, source.GetAncestorKeys(nested).ToArray());
		Assert.AreEqual(reads, _tree.ReadCount);
	}

	[TestMethod]
	public async Task TheTree_ShowsANestedFileAsAChildRowOfItsParent()
	{
		using FileTreeTestHost host = new(s_options, nesting: s_nesting);

		_ = host.Tree.AddFile("Counter.razor");
		_ = host.Tree.AddFile("Counter.razor.cs");
		_ = host.Tree.AddFile("Index.razor");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor", "Index.razor");

		TreeListRow parent = host.Controller.GetRows(0, 1)[0];

		Assert.IsTrue(parent.IsExpandable);
		Assert.IsFalse(parent.IsExpanded);

		await host.Controller.ExpandAsync(host.Tree.PathOf("Counter.razor"));

		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs", "Index.razor");

		Assert.AreEqual(1, host.Controller.GetRows(1, 1)[0].Depth);
	}

	[TestMethod]
	public async Task ANewNestedFile_AppearsUnderTheExpandedParent_AndTakesTheExpanderFromNoOne()
	{
		using FileTreeTestHost host = new(s_options, nesting: s_nesting);

		_ = host.Tree.AddFile("Counter.razor");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor");

		Assert.IsFalse(host.Controller.GetRows(0, 1)[0].IsExpandable);

		_ = host.Tree.AddFile("Counter.razor.cs");

		host.Source.Refresh(host.Tree.Root);

		await host.WaitForRowsAsync("Counter.razor");

		Assert.IsTrue(host.Controller.GetRows(0, 1)[0].IsExpandable);

		await host.Controller.ExpandAsync(host.Tree.PathOf("Counter.razor"));
		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs");

		_ = host.Tree.AddFile("Counter.razor.css");

		host.Source.Refresh(host.Tree.Root);

		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs", "Counter.razor.css");
	}

	[TestMethod]
	public async Task ANestedFile_ThatLosesItsParent_BecomesARowOfTheFolder()
	{
		using FileTreeTestHost host = new(s_options, nesting: s_nesting);

		_ = host.Tree.AddFile("Counter.razor");
		_ = host.Tree.AddFile("Counter.razor.cs");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor");
		await host.Controller.ExpandAsync(host.Tree.PathOf("Counter.razor"));
		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs");

		host.Tree.Delete(host.Tree.PathOf("Counter.razor"), onlyIfEmpty: false);
		host.Source.Refresh(host.Tree.Root);

		await host.WaitForRowsAsync("Counter.razor.cs");
		Assert.IsFalse(host.Controller.GetRows(0, 1)[0].IsExpandable);
	}

	[TestMethod]
	public async Task ARenameOfTheParent_CarriesTheNestedFile_AndKeepsTheParentExpanded()
	{
		using FileTreeTestHost host = new(s_options, nesting: s_nesting);

		_ = host.Tree.AddFile("Counter.razor");
		_ = host.Tree.AddFile("Counter.razor.cs");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor");
		await host.Controller.ExpandAsync(host.Tree.PathOf("Counter.razor"));
		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs");

		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("Clicker.razor");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		CollectionAssert.AreEqual(new[] { "Clicker.razor", "Clicker.razor.cs" }, host.Tree.Paths().ToArray());

		await host.WaitForRowsAsync("Clicker.razor", "Clicker.razor.cs");

		Assert.IsEmpty(host.Faults);

		UndoResult undo = await host.Service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);

		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.cs");
	}

	[TestMethod]
	public async Task ADropOnAFileWithNestedFiles_LandsInTheFolderOfTheFile()
	{
		using FileTreeTestHost host = new(s_options, nesting: s_nesting);

		_ = host.Tree.AddFile("Counter.razor");
		_ = host.Tree.AddFile("Counter.razor.cs");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor");

		DragPayload payload = new DragHub().ReadPayload(null, ["C:\\outside\\a.txt"], null);
		DropHit over = new(ItemIndex: 0, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1);

		TransferEffects effect = host.Coordinator.HandleDragOver(payload, hit: over, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.Copy, effect);
		StringAssert.Contains(host.Coordinator.State.Hint, "Copy a.txt to");
	}
}
