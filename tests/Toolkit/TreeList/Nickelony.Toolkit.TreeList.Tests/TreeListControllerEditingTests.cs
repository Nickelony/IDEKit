namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerEditingTests
{
	private readonly ScriptedEditPolicy _policy = new();

	private TreeListTestHost CreateHost()
	{
		return new(
			[
				TreeListTestHost.Folder("src", TreeListTestHost.File("main.cs")),
				TreeListTestHost.File("notes.txt"),
				TreeListTestHost.File(".gitignore"),
			],

			editPolicy: _policy
		);
	}

	[TestMethod]
	public void BeginRename_OfAFile_SelectsTheStem()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());

		TreeListEditState? edit = host.Controller.Edit;

		Assert.AreEqual(new NameSelectionRange(0, 5), edit?.Selection);
		Assert.AreEqual("notes.txt", edit?.Text);
		Assert.AreEqual(TreeListEditKind.Rename, edit?.Kind);
	}

	[TestMethod]
	public void BeginRename_OfAFolder_SelectsTheWholeName()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(0, InputModifiers.None);

		_ = host.Controller.BeginRename();

		Assert.AreEqual(new NameSelectionRange(0, 3), host.Controller.Edit?.Selection);
	}

	[TestMethod]
	public void BeginRename_OfAnItemThePolicyRefuses_ReturnsFalse()
	{
		using TreeListTestHost host = CreateHost();
		_policy.CanRenameItem = node => node.Name != "notes.txt";
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsFalse(host.Controller.BeginRename());
		Assert.IsNull(host.Controller.Edit);
	}

	[TestMethod]
	public void BeginRename_OfARowWhoseLabelShowsMoreThanItsName_StartsTheBoxFromTheEditText()
	{
		DelegateTreeListSource<FakeNode, string> source = new(getKey: node => node.Name, getRoots: () => [TreeListTestHost.File("util.txt")]);

		using TreeListController<FakeNode, string> controller = new(
			source,

			hooks: new TreeListControllerHooks<FakeNode>
			{
				DescribeItem = node => new TreeListItemDescriptor("src/" + node.Name) { EditText = node.Name },
			},

			editPolicy: _policy
		);

		controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(controller.BeginRename());
		Assert.AreEqual("util.txt", controller.Edit?.Text);
		Assert.AreEqual(new NameSelectionRange(0, 4), controller.Edit?.Selection);
	}

	[TestMethod]
	public void CycleEditSelection_MovesFromTheStemToTheWholeNameToTheExtension()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		host.Controller.CycleEditSelection();
		Assert.AreEqual(new NameSelectionRange(0, 9), host.Controller.Edit?.Selection);

		host.Controller.CycleEditSelection();
		Assert.AreEqual(new NameSelectionRange(6, 3), host.Controller.Edit?.Selection);
	}

	[TestMethod]
	public void SetEditText_ShowsTheIssueOfThePolicy()
	{
		using TreeListTestHost host = CreateHost();
		_policy.ValidateRequest = request => request.Text.Contains('/') ? new TreeListEditIssue(TreeListEditSeverity.Error, "No slash.") : null;
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		host.Controller.SetEditText("a/b");

		Assert.AreEqual("No slash.", host.Controller.Edit?.Issue?.Message);

		host.Controller.SetEditText("ab");

		Assert.IsNull(host.Controller.Edit?.Issue);
	}

	[TestMethod]
	public async Task CommitEditAsync_ThatTheHostAccepts_EndsTheEditAndSelectsTheKey()
	{
		using TreeListTestHost host = CreateHost();

		_policy.CommitRequest = request =>
		{
			host.Roots[1].Name = request.Text;
			host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>("notes.txt", request.Text));

			return TreeListEditResult.Committed(request.Text);
		};

		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("renamed.txt");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		Assert.IsNull(host.Controller.Edit);
		Assert.AreEqual("renamed.txt", _policy.Commits[0].Text);

		Assert.AreSequenceEqual(["renamed.txt"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task CommitEditAsync_WithNoEditOpen_IsIgnored()
	{
		using TreeListTestHost host = CreateHost();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("x");

		Assert.AreEqual(TreeListEditOutcome.Ignored, outcome);
		Assert.IsEmpty(_policy.Commits);
	}

	[TestMethod]
	public async Task CommitEditAsync_WhileACommitRuns_IsIgnoredAndTheRunningCommitGoesOn()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TaskCompletionSource<TreeListEditResult> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_policy.CommitWork = (_, _) => gate.Task;

		Task<TreeListEditOutcome> running = host.Controller.CommitEditAsync("renamed.txt");
		TreeListEditOutcome second = await host.Controller.CommitEditAsync("other.txt");

		Assert.AreEqual(TreeListEditOutcome.Ignored, second);
		Assert.HasCount(1, _policy.Commits);

		gate.SetResult(TreeListEditResult.Committed("renamed.txt"));

		Assert.AreEqual(TreeListEditOutcome.Committed, await running);
	}

	[TestMethod]
	public async Task CommitEditAsync_WithATokenTheCallerCancels_EndsAsCanceled_AndLeavesTheBoxOpen()
	{
		using TreeListTestHost host = CreateHost();
		using CancellationTokenSource cancel = new();

		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		_policy.CommitWork = async (_, token) =>
		{
			await Task.Delay(Timeout.Infinite, token);
			return TreeListEditResult.Committed("never");
		};

		Task<TreeListEditOutcome> committing = host.Controller.CommitEditAsync("renamed.txt", cancel.Token);

		cancel.Cancel();

		Assert.AreEqual(TreeListEditOutcome.Canceled, await committing);
		Assert.IsNotNull(host.Controller.Edit);
	}

	[TestMethod]
	public async Task CommitEditAsync_WithTheOriginalName_ClosesTheBoxAsUnchangedWithoutAskingTheHost()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("notes.txt");

		Assert.AreEqual(TreeListEditOutcome.Unchanged, outcome);
		Assert.IsEmpty(_policy.Commits);
		Assert.IsNull(host.Controller.Edit);
	}

	[TestMethod]
	public async Task CommitEditAsync_WithAnErrorIssue_KeepsTheBoxOpenAndCommitsNothing()
	{
		using TreeListTestHost host = CreateHost();
		_policy.ValidateRequest = _ => new TreeListEditIssue(TreeListEditSeverity.Error, "Nope.");
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("x");

		Assert.AreEqual(TreeListEditOutcome.Rejected, outcome);
		Assert.IsEmpty(_policy.Commits);
		Assert.IsNotNull(host.Controller.Edit);
	}

	[TestMethod]
	public async Task CommitEditAsync_ThatTheHostRejects_KeepsTheBoxOpenWithTheIssue()
	{
		using TreeListTestHost host = CreateHost();
		_policy.CommitRequest = _ => TreeListEditResult.Rejected(new TreeListEditIssue(TreeListEditSeverity.Error, "Exists."));
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("x");

		Assert.AreEqual(TreeListEditOutcome.Rejected, outcome);
		Assert.AreEqual("Exists.", host.Controller.Edit?.Issue?.Message);
	}

	[TestMethod]
	public async Task CommitEditAsync_WhenTheHostThrows_ReportsAFailure()
	{
		using TreeListTestHost host = CreateHost();
		_policy.CommitRequest = _ => throw new IOException("disk full");
		host.Controller.SelectRow(1, InputModifiers.None);
		_ = host.Controller.BeginRename();

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("x");

		Assert.AreEqual(TreeListEditOutcome.Failed, outcome);
		Assert.AreEqual("disk full", host.Controller.Edit?.Issue?.Message);
	}

	[TestMethod]
	public async Task BeginCreateAsync_ExpandsTheParentAndShowsAPlaceholderRowFirst()
	{
		using TreeListTestHost host = CreateHost();

		bool opened = await host.Controller.BeginCreateAsync("src", isContainer: false);

		Assert.IsTrue(opened);

		IReadOnlyList<TreeListRow> rows = host.Controller.GetRows(0, 5);

		Assert.AreEqual(TreeListRowKind.Placeholder, rows[1].Kind);
		Assert.AreEqual("src", rows[1].Key);
		Assert.AreEqual(1, host.Controller.Edit?.RowIndex);
		Assert.AreEqual(TreeListEditKind.Create, host.Controller.Edit?.Kind);
	}

	[TestMethod]
	public async Task BeginCreateInRootAsync_ShowsThePlaceholderAtTheTop()
	{
		using TreeListTestHost host = CreateHost();

		Assert.IsTrue(await host.Controller.BeginCreateInRootAsync(isContainer: true));

		Assert.AreEqual(TreeListRowKind.Placeholder, host.Controller.GetRows(0, 1)[0].Kind);
		Assert.IsNull(host.Controller.GetRows(0, 1)[0].Key);
		Assert.AreEqual(4, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task CommitEditAsync_OfACreate_RemovesThePlaceholderAndPassesTheParent()
	{
		using TreeListTestHost host = CreateHost();
		_ = await host.Controller.BeginCreateAsync("src", isContainer: false);

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("new.cs");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		Assert.AreEqual("src", _policy.Commits[0].Key);
		Assert.IsTrue(_policy.Commits[0].HasItem);
		Assert.AreEqual(TreeListEditKind.Create, _policy.Commits[0].Kind);
		Assert.IsFalse(host.Controller.GetRows(0, 10).Any(row => row.Kind == TreeListRowKind.Placeholder));
	}

	[TestMethod]
	public async Task CommitEditAsync_OfACreateInTheRoot_PassesNoParent()
	{
		using TreeListTestHost host = CreateHost();
		_ = await host.Controller.BeginCreateInRootAsync(isContainer: false);

		_ = await host.Controller.CommitEditAsync("top.txt");

		Assert.IsFalse(_policy.Commits[0].HasItem);
	}

	[TestMethod]
	public async Task CommitEditAsync_OfACreateWithoutText_ClosesAsUnchangedAndRemovesThePlaceholder()
	{
		using TreeListTestHost host = CreateHost();
		_ = await host.Controller.BeginCreateAsync("src", isContainer: false);

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("  ");

		Assert.AreEqual(TreeListEditOutcome.Unchanged, outcome);
		Assert.IsEmpty(_policy.Commits);
		Assert.AreEqual(4, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task CancelEdit_OfACreate_RemovesThePlaceholder()
	{
		using TreeListTestHost host = CreateHost();
		_ = await host.Controller.BeginCreateAsync("src", isContainer: false);

		host.Controller.CancelEdit();

		Assert.IsNull(host.Controller.Edit);
		Assert.IsFalse(host.Controller.GetRows(0, 10).Any(row => row.Kind == TreeListRowKind.Placeholder));
	}

	[TestMethod]
	public async Task BeginCreateAsync_OfAnEmptyContainer_StillOpensTheBox()
	{
		using TreeListTestHost host = new([TreeListTestHost.Folder("empty")], editPolicy: _policy);

		bool opened = await host.Controller.BeginCreateAsync("empty", isContainer: false);

		Assert.IsTrue(opened);
		Assert.AreEqual(TreeListRowKind.Placeholder, host.Controller.GetRows(1, 1)[0].Kind);
	}

	[TestMethod]
	public void ATreeWithoutAnEditPolicy_CannotRename()
	{
		using TreeListTestHost host = new([TreeListTestHost.File("a")]);
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsFalse(host.Controller.BeginRename());
	}
}
