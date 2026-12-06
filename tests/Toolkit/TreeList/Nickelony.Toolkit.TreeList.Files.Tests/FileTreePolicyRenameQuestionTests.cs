namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileTreePolicyRenameQuestionTests
{
	private readonly List<FileRenameRequest> _questions = [];

	private Func<FileRenameRequest, CancellationToken, Task<bool>> Answer(bool answer)
	{
		return (request, _) =>
		{
			_questions.Add(request);
			return Task.FromResult(answer);
		};
	}

	private static Task<TreeListEditResult> RenameAsync(FileTreeTestHost host, string path, string typed, CancellationToken cancellationToken = default)
	{
		return host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Rename, typed)
			{
				HasItem = true,
				Item = new FileTreeItem(path, Path.GetFileName(path), IsDirectory: false),
				Key = path,
			},

			cancellationToken
		);
	}

	[TestMethod]
	public async Task ARename_AsksOnceWithThePathAndTheTypedName_AndRenamesWhenTheAnswerIsYes()
	{
		using FileTreeTestHost host = new(confirmRenameAsync: Answer(true));
		string file = host.Tree.AddFile("a.txt");

		TreeListEditResult result = await RenameAsync(host, file, "b.txt");

		Assert.AreEqual(TreeListEditOutcome.Committed, result.Outcome);
		Assert.AreSequenceEqual(["b.txt"], [.. host.Tree.Paths()]);

		FileRenameRequest question = _questions.Single();

		Assert.AreEqual(file, question.FilePath);
		Assert.AreEqual("b.txt", question.NewName);
	}

	[TestMethod]
	public async Task ARename_WhoseAnswerIsNo_IsRejectedWithTheCanceledMessage_AndChangesNothing()
	{
		using FileTreeTestHost host = new(confirmRenameAsync: Answer(false));
		string file = host.Tree.AddFile("a.txt");

		TreeListEditResult result = await RenameAsync(host, file, "b.txt");

		Assert.AreEqual(TreeListEditOutcome.Rejected, result.Outcome);
		Assert.AreEqual(host.Service.Messages.OperationCanceled, result.Issue?.Message);
		Assert.AreEqual(TreeListEditSeverity.Error, result.Issue?.Severity);
		Assert.AreSequenceEqual(["a.txt"], [.. host.Tree.Paths()]);
		Assert.AreEqual(0, host.Service.History.UndoDescriptions.Count);
		Assert.HasCount(1, _questions);
	}

	[TestMethod]
	public async Task ARename_ThroughTheController_StaysInTheBoxWhenTheAnswerIsNo()
	{
		using FileTreeTestHost host = new(confirmRenameAsync: Answer(false));
		_ = host.Tree.AddFile("a.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("a.txt");
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("b.txt");

		Assert.AreEqual(TreeListEditOutcome.Rejected, outcome);
		Assert.IsNotNull(host.Controller.Edit, "The box stays open, so the user can change the name or cancel.");
		Assert.AreSequenceEqual(["a.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task ARename_ThatThePlanRefuses_IsStillRefusedForItsReason_AfterAYes()
	{
		using FileTreeTestHost host = new(confirmRenameAsync: Answer(true));
		string file = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("b.txt");

		TreeListEditResult result = await RenameAsync(host, file, "b.txt");

		Assert.AreEqual(TreeListEditOutcome.Rejected, result.Outcome);
		Assert.Contains("already exists", result.Issue?.Message!);
	}

	[TestMethod]
	public async Task ACreation_NeverAsks()
	{
		using FileTreeTestHost host = new(confirmRenameAsync: Answer(false));

		TreeListEditResult result = await host.Policy.CommitAsync(
			new TreeListEditRequest<FileTreeItem, string>(TreeListEditKind.Create, "n.txt"),
			CancellationToken.None
		);

		Assert.AreEqual(TreeListEditOutcome.Committed, result.Outcome);
		Assert.IsEmpty(_questions);
	}

	[TestMethod]
	public async Task ATreeWithNoQuestion_RenamesWithoutAsking()
	{
		using FileTreeTestHost host = new();
		string file = host.Tree.AddFile("a.txt");

		TreeListEditResult result = await RenameAsync(host, file, "b.txt");

		Assert.AreEqual(TreeListEditOutcome.Committed, result.Outcome);
		Assert.AreSequenceEqual(["b.txt"], [.. host.Tree.Paths()]);
	}

	[TestMethod]
	public async Task TheQuestion_ReceivesTheTokenOfTheCommit()
	{
		CancellationToken seen = default;

		using FileTreeTestHost host = new(
			confirmRenameAsync: (_, token) =>
			{
				seen = token;
				return Task.FromResult(true);
			}
		);

		string file = host.Tree.AddFile("a.txt");
		using CancellationTokenSource source = new();

		_ = await RenameAsync(host, file, "b.txt", source.Token);

		Assert.AreEqual(source.Token, seen);
	}
}
