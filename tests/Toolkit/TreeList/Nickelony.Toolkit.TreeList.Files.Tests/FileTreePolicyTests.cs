using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreePolicyTests
{
	private static DropHit Over(int row, double y = 0.5) => new(ItemIndex: row, Fraction: y, Offset: 10.0, SegmentIndex: -1);

	private static DragPayload ExternalFiles(params string[] paths) => new DragHub().ReadPayload(null, paths, null);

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
		Assert.AreSequenceEqual(["src", "src/java", "src/java/App.cs"], [.. host.Tree.Paths()]);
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

		FileOperationResult result = await host.Service.RenameAsync(host.Tree.PathOf("r/s"), "q", cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);

		await host.WaitForRowsAsync("r", "q", "t", "f.txt", "g.txt");

		Assert.AreSequenceEqual([host.Tree.PathOf("r/q/t/f.txt")], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void Validate_OfARenameToAnExistingName_ShowsAnIssue()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");
		FileTreeItem item = new(file, "a.txt", false);

		TreeListEditIssue? issue = host.Policy.Validate(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, "b.txt")
			{
				HasItem = true,
				Item = item,
				Key = file,
			}
		);

		Assert.AreEqual(TreeListEditSeverity.Error, issue?.Severity);
		Assert.Contains("already exists", issue?.Message!);
	}

	[TestMethod]
	public void Validate_OfANameThatOnlyWarns_MapsTheWarningToTheTreeListIssue()
	{
		using FileTreeTestHost host = new(namePolicy: FileNamePolicy.Linux);

		TreeListEditIssue? issue = host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, ".config"));

		Assert.AreEqual(TreeListEditSeverity.Warning, issue?.Severity);
		Assert.IsFalse(string.IsNullOrEmpty(issue?.Message));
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
		{
			issue = host.Policy.Validate(
				new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, typed)
				{
					HasItem = true,
					Item = item,
					Key = file,
				}
			);
		}

		Assert.AreEqual(1, host.Tree.ReadCount - before);
		Assert.Contains("already exists", issue?.Message!);
	}

	[TestMethod]
	public async Task Validate_AfterACommit_SeesWhatTheCommitCreated()
	{
		using FileTreeTestHost host = new();
		TreeListEditRequest<FileTreeItem, string> create = new(TreeListEditKind.Create, "n.txt");

		Assert.IsNull(host.Policy.Validate(create));

		_ = await host.Policy.CommitAsync(create, CancellationToken.None);

		Assert.Contains("already exists", host.Policy.Validate(create)?.Message!);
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

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "a/b/c.txt"),
			CancellationToken.None
		);

		Assert.AreEqual(TreeListEditOutcome.Committed, result.Outcome);
		Assert.AreEqual(host.Tree.PathOf("a/b/c.txt"), result.Key);

		Assert.AreSequenceEqual(["a", "a/b", "a/b/c.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task CommitAsync_OfARefusedRename_IsRejectedWithTheReason()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, "b.txt")
			{
				HasItem = true,
				Item = new FileTreeItem(file, "a.txt", false),
				Key = file,
			},

			CancellationToken.None
		);

		Assert.AreEqual(TreeListEditOutcome.Rejected, result.Outcome);
		Assert.Contains("already exists", result.Issue?.Message!);
	}

	[TestMethod]
	public async Task CommitAsync_WhenTheDiskFails_ReportsAFailure()
	{
		using FileTreeTestHost host = new();
		host.Tree.FailWhen = (verb, path) => true;

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "a.txt"),
			CancellationToken.None
		);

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
		Assert.AreEqual(1, host.Service.History.UndoSteps.Count);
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
		Assert.AreSequenceEqual([host.Tree.PathOf("a/b/c.txt")], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void Decide_OfFilesFromTheSystem_CopiesIntoTheFolderUnderThePointer()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();
		DragPayload payload = ExternalFiles("C:\\outside\\a.txt");

		TransferEffects effect = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy | TransferEffects.Move,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.Copy, effect);
		Assert.AreEqual(DropIndicatorKind.Item, host.Coordinator.State.Indicator);

		Assert.Contains("Copy a.txt to target", host.Coordinator.State.Hint!);
	}

	[TestMethod]
	public void Decide_WithMessages_WordsTheHintOfACopyOfOneItemAndOfSeveral()
	{
		FileOperationMessages messages = FileOperationMessages.Default with
		{
			CopyHintFormat = "{0} nach {1} kopieren",
			ItemCountFormat = new PluralText("de", "{0} Elemente"),
		};

		foreach ((string[] paths, string hint) in new (string[], string)[]
		{
			(["C:\\outside\\a.txt"], "a.txt nach target kopieren"),
			(["C:\\outside\\a.txt", "C:\\outside\\b.txt"], "2 Elemente nach target kopieren"),
		})
		{
			using FileTreeTestHost host = new(messages: messages);
			_ = host.Tree.AddFolder("target");
			host.Source.Refresh();

			_ = host.Coordinator.HandleDragOver(
				ExternalFiles(paths),
				hit: Over(0),
				modifiers: InputModifiers.None,
				allowedEffects: TransferEffects.Copy | TransferEffects.Move,
				pointerY: 100.0,
				viewportHeight: 400.0
			);

			Assert.AreEqual(hint, host.Coordinator.State.Hint);
		}
	}

	[TestMethod]
	[DataRow(2, "2 elementy nach target kopieren")]
	[DataRow(5, "5 elementow nach target kopieren")]
	[DataRow(22, "22 elementy nach target kopieren")]
	public void Decide_WithPluralForms_WordsTheHintInTheFormOfTheCountOfItems(int count, string hint)
	{
		FileOperationMessages messages = FileOperationMessages.Default with
		{
			CopyHintFormat = "{0} nach {1} kopieren",
			ItemCountFormat = new PluralText("pl", "{0} elementu")
			{
				One = "{0} element",
				Few = "{0} elementy",
				Many = "{0} elementow",
			},
		};

		string[] paths = [.. Enumerable.Range(0, count).Select(index => "C:\\outside\\file" + index + ".txt")];

		using FileTreeTestHost host = new(messages: messages);
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();

		_ = host.Coordinator.HandleDragOver(
			ExternalFiles(paths),
			hit: Over(0),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy | TransferEffects.Move,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(hint, host.Coordinator.State.Hint);
	}

	[TestMethod]
	public async Task Decide_WithMessages_WordsTheRefusalOfAFolderOnItselfAndOfAMoveIntoTheSameFolder()
	{
		FileOperationMessages messages = FileOperationMessages.Default with
		{
			DropIntoItself = "Nicht in sich selbst.",
			DropIntoSameFolder = "Schon in diesem Ordner.",
		};

		using FileTreeTestHost host = new(messages: messages);
		_ = host.Tree.AddFolder("src/inner");
		_ = host.Tree.AddFile("src/a.txt");
		host.Source.Refresh();

		await host.WaitForRowsAsync("src");
		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));
		await host.WaitForRowsAsync("src", "inner", "a.txt");

		// Files from outside the hub name the folder, so only the policy can refuse it, over the folder inside it.
		_ = host.Coordinator.HandleDragOver(
			ExternalFiles(host.Tree.PathOf("src")),
			hit: Over(1),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Move | TransferEffects.Copy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual("Nicht in sich selbst.", host.Coordinator.State.Hint);

		host.Controller.SelectRow(2, InputModifiers.None);
		host.Coordinator.HandlePress(2, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		_ = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(2),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Move | TransferEffects.Copy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual("Schon in diesem Ordner.", host.Coordinator.State.Hint);
	}

	[TestMethod]
	public async Task TheEditPolicy_WithMessages_WordsTheIssuesAndTheReasonOfARejectedRename()
	{
		FileOperationMessages messages = FileOperationMessages.Default with { AlreadyExistsInFolderFormat = "\"{0}\" gibt es schon.", FileCannotHoldFormat = "\"{0}\" ist eine Datei." };

		using FileTreeTestHost host = new(messages: messages);
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");

		Assert.AreEqual(
			"\"a.txt\" ist eine Datei.",
			host.Policy.Validate(new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "a.txt/x.md"))?.Message
		);

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, "b.txt")
			{
				HasItem = true,
				Item = new FileTreeItem(file, "a.txt", false),
				Key = file,
			},

			CancellationToken.None
		);

		Assert.AreEqual(TreeListEditOutcome.Rejected, result.Outcome);
		Assert.AreEqual("\"b.txt\" gibt es schon.", result.Issue?.Message);
	}

	[TestMethod]
	public void Decide_OfTextOnlyFromTheSystem_IsRefused()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();
		DragPayload payload = new DragHub().ReadPayload(null, [], "just text");

		TransferEffects effect = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public async Task DraggingAFileOntoAFolderOfTheTree_MovesItAndPrimaryCopiesIt()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("target");
		string file = host.Tree.AddFile("a.txt");
		host.Source.Refresh();
		await host.WaitForRowsAsync("target", "a.txt");
		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

		TransferEffects plain = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		TransferEffects primary = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.Primary,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		DropResult drop = host.Coordinator.HandleDrop(payload, hit: Over(0), modifiers: InputModifiers.None, allowedEffects: Both);
		host.Coordinator.HandleDragFinished(drop.Effect);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.Move, plain);
		Assert.AreEqual(TransferEffects.Copy, primary);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

		Assert.AreSequenceEqual(["target", "target/a.txt"], [.. host.Tree.Paths()]);
		Assert.AreSequenceEqual([host.Tree.PathOf("target/a.txt")], result.NewKeys.ToArray());

		Assert.AreNotEqual(file, result.NewKeys[0]);
	}

	[TestMethod]
	public async Task TheCopyKey_IsTheOneOfTheDragOptionsOfTheTree()
	{
		using FileTreeTestHost host = new(dragOptions: DragOptions.Default with { CopyModifiers = InputModifiers.Shift });
		_ = host.Tree.AddFolder("target");
		_ = host.Tree.AddFile("a.txt");
		host.Source.Refresh();
		await host.WaitForRowsAsync("target", "a.txt");
		host.Controller.SelectRow(1, InputModifiers.None);
		host.Coordinator.HandlePress(1, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

		TransferEffects shift = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.Shift,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		TransferEffects primary = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.Primary,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.Copy, shift, "The tree names Shift as its copy key.");
		Assert.AreEqual(TransferEffects.Move, primary, "The policy no longer copies with the default key.");

		host.Coordinator.HandleDragFinished(TransferEffects.None);
	}

	[TestMethod]
	public async Task DroppingFilesFromTheSystemOnEmptySpace_CopiesThemIntoTheRoot()
	{
		using FileTreeTestHost host = new();
		string outside = host.Tree.AddFile("elsewhere/x.txt");
		_ = host.Tree.AddFolder("target");
		host.Source.Refresh();

		DropResult drop = host.Coordinator.HandleDrop(
			payload: ExternalFiles(outside),
			hit: DropHit.None,
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Copy
		);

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

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		TransferEffects effect = host.Coordinator.HandleDragOver(
			payload,
			hit: Over(1),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Move | TransferEffects.Copy,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.Contains("already", host.Coordinator.State.Hint!);
	}

	[TestMethod]
	public async Task Dropping_AFolderOnItselfOrOnADescendant_IsRefusedWhileHovering()
	{
		using FileTreeTestHost host = new();
		_ = host.Tree.AddFolder("src/inner");
		_ = host.Tree.AddFile("src/inner/a.txt");
		host.Source.Refresh();

		await host.WaitForRowsAsync("src");
		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));
		await host.WaitForRowsAsync("src", "inner");

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Coordinator.HandlePress(0, InputModifiers.None);

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		foreach (int row in new[] { 0, 1 })
		{
			TransferEffects effect = host.Coordinator.HandleDragOver(
				payload,
				hit: Over(row),
				modifiers: InputModifiers.None,
				allowedEffects: TransferEffects.Move | TransferEffects.Copy,
				pointerY: 100.0,
				viewportHeight: 400.0
			);

			Assert.AreEqual(TransferEffects.None, effect);
			Assert.Contains("itself", host.Coordinator.State.Hint!);
		}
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

		SystemDragRequest? request = host.Coordinator.StartDrag();

		Assert.AreSequenceEqual([file], request?.FilePaths.ToArray());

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

		SystemDragRequest request = host.Coordinator.StartDrag()!;
		DragPayload payload = host.Hub.ReadPayload(request.DescriptorText, [], null);

		DropResult drop = host.Coordinator.HandleDrop(
			payload,
			hit: Over(0),
			modifiers: InputModifiers.None,
			allowedEffects: TransferEffects.Move | TransferEffects.Copy
		);

		host.Coordinator.HandleDragFinished(drop.Effect);
		_ = await drop.Completion;

		UndoResult undo = await host.Service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		await host.WaitForRowsAsync("target", "a.txt");
		Assert.AreSequenceEqual(["a.txt", "target"], [.. host.Tree.Paths()]);
	}
}
