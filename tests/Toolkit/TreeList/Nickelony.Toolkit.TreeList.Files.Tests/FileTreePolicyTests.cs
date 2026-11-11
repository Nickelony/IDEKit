namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreePolicyTests
{
	private static TreeListHit Over(int row, double y = 0.5) => new(RowIndex: row, YFraction: y, XOffset: 10.0, SegmentIndex: -1);

	private static TreeListDragPayload ExternalFiles(params string[] paths) => new TreeListDragHub().ReadPayload(null, paths, null);

	[TestMethod]
	public async Task TheTree_ListsTheFoldersAndFilesOfTheRootAndExpandsAFolder()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("src");

		_ = host.Tree.AddFile("src/main.cs");
		_ = host.Tree.AddFile("readme.md");

		host.Source.Refresh();

		await host.WaitForRowsAsync("src", "readme.md");
		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));

		await host.WaitForRowsAsync("src", "main.cs", "readme.md");
	}

	[TestMethod]
	public void CanRename_IsFalseForTheRootAndForAReadOnlyItem()
	{
		using FileTreeTestHost host = new();

		Assert.IsFalse(host.Policy.CanRename(host.Source.RootItem));
		Assert.IsFalse(host.Policy.CanRename(new FileTreeItem(host.Tree.PathOf("a"), "a", false) { IsReadOnly = true }));
		Assert.IsTrue(host.Policy.CanRename(new FileTreeItem(host.Tree.PathOf("a"), "a", false)));
	}

	[TestMethod]
	public async Task ARenameOfACompactRow_StartsFromTheNameOfTheDeepestFolderAndRenamesThatFolder()
	{
		using FileTreeTestHost host = new(FileTreeSourceOptions.Default);
		_ = host.Tree.AddFile("src/main/App.cs");

		host.Source.Refresh();

		await host.WaitForRowsAsync("src/main");
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());
		Assert.AreEqual("main", host.Controller.Edit?.Text);

		host.Controller.SetEditText("java");

		Assert.IsNull(host.Controller.Edit?.Issue);

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("java");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		CollectionAssert.AreEqual(new[] { "src", "src/java", "src/java/App.cs" }, host.Tree.Paths().ToArray());
	}

	[TestMethod]
	public async Task ARenamedFolder_KeepsItsExpandedSubfoldersAndItsSelectionBelow()
	{
		using FileTreeTestHost host = new();

		_ = host.Tree.AddFile("r/s/t/f.txt");
		_ = host.Tree.AddFile("r/s/g.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("r");

		await host.Controller.ExpandAsync(host.Tree.PathOf("r"));
		await host.Controller.ExpandAsync(host.Tree.PathOf("r/s"));
		await host.Controller.ExpandAsync(host.Tree.PathOf("r/s/t"));

		await host.WaitForRowsAsync("r", "s", "t", "f.txt", "g.txt");

		host.Controller.SelectKeys([host.Tree.PathOf("r/s/t/f.txt")]);

		FileOperationResult result = await host.Service.RenameAsync(host.Tree.PathOf("r/s"), "q", CancellationToken.None);

		Assert.IsTrue(result.Succeeded);

		await host.WaitForRowsAsync("r", "q", "t", "f.txt", "g.txt");

		CollectionAssert.AreEqual(new[] { host.Tree.PathOf("r/q/t/f.txt") }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void Validate_OfARenameToAnExistingName_ShowsAnIssue()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");
		FileTreeItem item = new(file, "a.txt", false);

		TreeListEditIssue? issue = host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, "b.txt") { HasItem = true, Item = item, Key = file });

		Assert.AreEqual(TreeListEditSeverity.Error, issue?.Severity);
		StringAssert.Contains(issue?.Message, "already exists");
	}

	[TestMethod]
	public void Validate_OnEveryKeyOfOneName_ReadsTheFolderOnce()
	{
		using FileTreeTestHost host = new();

		string file = host.Tree.AddFile("a.txt");

		_ = host.Tree.AddFile("b.txt");

		FileTreeItem item = new(file, "a.txt", false);
		int before = host.Tree.ReadCount;
		TreeListEditIssue? issue = null;

		foreach (string typed in new[] { "b", "b.", "b.t", "b.tx", "b.txt" })
			issue = host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, typed) { HasItem = true, Item = item, Key = file });

		Assert.AreEqual(1, host.Tree.ReadCount - before);
		StringAssert.Contains(issue?.Message, "already exists");
	}

	[TestMethod]
	public async Task Validate_AfterACommit_SeesWhatTheCommitCreated()
	{
		using FileTreeTestHost host = new();
		TreeListEditRequest<FileTreeItem, string> create = new(TreeListEditKind.Create, "n.txt");

		Assert.IsNull(host.Policy.Validate(create));

		_ = await host.Policy.CommitAsync(create, CancellationToken.None);

		StringAssert.Contains(host.Policy.Validate(create)?.Message, "already exists");
	}

	[TestMethod]
	public void Validate_OfACreateThroughAFile_ShowsAnIssueAndOfAFreeNestedPathNone()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFile("docs");

		TreeListEditIssue? blocked = host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "docs/x.md"));
		TreeListEditIssue? free = host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "other/x.md"));

		Assert.IsNotNull(blocked);
		Assert.IsNull(free);
	}

	[TestMethod]
	public void Validate_OfEmptyText_ShowsNoIssue()
	{
		using FileTreeTestHost host = new();
		Assert.IsNull(host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, string.Empty)));
	}

	[TestMethod]
	public async Task CommitAsync_OfACreate_CreatesTheItemsAndReturnsTheKeyToSelect()
	{
		using FileTreeTestHost host = new();

		TreeListEditResult result = await host.Policy.CommitAsync(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "a/b/c.txt"), CancellationToken.None);

		Assert.AreEqual(TreeListEditOutcome.Committed, result.Outcome);
		Assert.AreEqual(host.Tree.PathOf("a/b/c.txt"), result.ResultKey);

		CollectionAssert.AreEqual(new[] { "a", "a/b", "a/b/c.txt" }, host.Tree.Paths().ToArray());
	}

	[TestMethod]
	public async Task CommitAsync_OfARefusedRename_IsRejectedWithTheReason()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, "b.txt") { HasItem = true, Item = new FileTreeItem(file, "a.txt", false), Key = file },
			CancellationToken.None
		);

		Assert.AreEqual(TreeListEditOutcome.Rejected, result.Outcome);
		StringAssert.Contains(result.Issue?.Message, "already exists");
	}

	[TestMethod]
	public async Task CommitAsync_WhenTheDiskFails_ReportsAFailure()
	{
		using FileTreeTestHost host = new();
		host.Tree.FailWhen = (verb, path) => true;

		TreeListEditResult result = await host.Policy.CommitAsync(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "a.txt"), CancellationToken.None);

		Assert.AreEqual(TreeListEditOutcome.Failed, result.Outcome);
	}

	[TestMethod]
	public async Task RenamingThroughTheController_RenamesTheFileAndSelectsTheNewRow()
	{
		using FileTreeTestHost host = new();

		_ = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");

		host.Source.Refresh();
		await host.WaitForRowsAsync("a.txt", "b.txt");
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());
		host.Controller.SetEditText("c.txt");
		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("c.txt");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		await host.WaitForRowsAsync("b.txt", "c.txt");
		Assert.AreEqual(1, host.Service.History.UndoCount);
	}

	[TestMethod]
	public async Task CreatingANestedPathThroughTheController_RevealsAndSelectsTheNewFile()
	{
		using FileTreeTestHost host = new();
		host.Source.Refresh();

		Assert.IsTrue(await host.Controller.BeginCreateInRootAsync(isContainer: false));
		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("a/b/c.txt");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		await host.WaitForRowsAsync("a", "b", "c.txt");
		CollectionAssert.AreEqual(new[] { host.Tree.PathOf("a/b/c.txt") }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void Decide_OfFilesFromTheSystem_CopiesIntoTheFolderUnderThePointer()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();
		TreeListDragPayload payload = ExternalFiles("C:\\outside\\a.txt");

		TransferEffects effect = host.Coordinator.HandleDragOver(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy | TransferEffects.Move, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.Copy, effect);
		Assert.AreEqual(DropIndicatorKind.Row, host.Coordinator.State.Indicator);

		StringAssert.Contains(host.Coordinator.State.Text, "Copy a.txt to target");
	}

	[TestMethod]
	public void Decide_OfTextOnlyFromTheSystem_IsRefused()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();
		TreeListDragPayload payload = new TreeListDragHub().ReadPayload(null, [], "just text");

		TransferEffects effect = host.Coordinator.HandleDragOver(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public async Task DraggingAFileOntoAFolderOfTheTree_MovesItAndControlCopiesIt()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		string file = host.Tree.AddFile("a.txt");
		host.Source.Refresh();
		await host.WaitForRowsAsync("target", "a.txt");
		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		TreeListDragRequest request = host.Coordinator.StartDrag()!;
		TreeListDragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

		TransferEffects plain = host.Coordinator.HandleDragOver(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: Both, pointerY: 100.0, viewportHeight: 400.0);
		TransferEffects control = host.Coordinator.HandleDragOver(payload, hit: Over(0), modifiers: InputModifiers.Control, allowedEffects: Both, pointerY: 100.0, viewportHeight: 400.0);

		TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: Both);
		host.Coordinator.HandleDragFinished(drop.Effect);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.Move, plain);
		Assert.AreEqual(TransferEffects.Copy, control);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

		CollectionAssert.AreEqual(new[] { "target", "target/a.txt" }, host.Tree.Paths().ToArray());
		CollectionAssert.AreEqual(new object[] { host.Tree.PathOf("target/a.txt") }, result.NewKeys.ToArray());

		Assert.AreNotEqual(file, result.NewKeys[0]);
	}

	[TestMethod]
	public async Task DroppingFilesFromTheSystemOnEmptySpace_CopiesThemIntoTheRoot()
	{
		using FileTreeTestHost host = new();
		string outside = host.Tree.AddFile("elsewhere/x.txt");
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();

		TreeListDropResult drop = host.Coordinator.HandleDrop(payload: ExternalFiles(outside), hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.IsTrue(host.Tree.Paths().Contains("x.txt"));
		Assert.IsTrue(host.Tree.Paths().Contains("elsewhere/x.txt"));
	}

	[TestMethod]
	public async Task Dropping_OnTheFolderTheItemIsIn_IsRefused()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("src");
		_ = host.Tree.AddFile("src/a.txt");
		host.Source.Refresh();

		await host.WaitForRowsAsync("src");
		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));
		await host.WaitForRowsAsync("src", "a.txt");

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		TreeListDragRequest request = host.Coordinator.StartDrag()!;
		TreeListDragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		TransferEffects effect = host.Coordinator.HandleDragOver(payload, hit: Over(1), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move | TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.None, effect);
		StringAssert.Contains(host.Coordinator.State.Text, "already");
	}

	[TestMethod]
	public async Task TheDraggedFilesCarryTheirPathsForTheSystem()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");
		host.Source.Refresh();
		await host.WaitForRowsAsync("a.txt");
		host.Controller.SelectRow(0, InputModifiers.None);
		host.Coordinator.HandlePress(0, InputModifiers.None);

		TreeListDragRequest? request = host.Coordinator.StartDrag();

		CollectionAssert.AreEqual(new[] { file }, request?.FilePaths.ToArray());

		Assert.AreEqual(TransferEffects.Move | TransferEffects.Copy, request?.AllowedEffects);
		Assert.AreEqual("files", request?.Session.SourceKind);
	}

	[TestMethod]
	public void AReadOnlyItem_CanOnlyBeCopied()
	{
		using FileTreeTestHost host = new();
		FileTreeItem readOnly = new(host.Tree.PathOf("a"), "a", false) { IsReadOnly = true };

		Assert.AreEqual(TransferEffects.Copy, host.Policy.GetAllowedEffects([readOnly]));
		Assert.AreEqual(TransferEffects.Move | TransferEffects.Copy, host.Policy.GetAllowedEffects([readOnly with { IsReadOnly = false }]));
	}

	[TestMethod]
	public async Task UndoingAMoveThroughTheTree_ReloadsTheFolders()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		_ = host.Tree.AddFile("a.txt");
		host.Source.Refresh();
		await host.WaitForRowsAsync("target", "a.txt");
		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		TreeListDragRequest request = host.Coordinator.StartDrag()!;
		TreeListDragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);
		TreeListDropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move | TransferEffects.Copy);

		host.Coordinator.HandleDragFinished(drop.Effect);
		_ = await drop.Completion;

		UndoResult undo = await host.Service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		await host.WaitForRowsAsync("target", "a.txt");
		CollectionAssert.AreEqual(new[] { "a.txt", "target" }, host.Tree.Paths().ToArray());
	}
}
