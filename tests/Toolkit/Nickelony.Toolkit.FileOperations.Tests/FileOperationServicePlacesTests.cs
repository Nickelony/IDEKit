namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers the author and the paths that an operation names, by which several authors undo in one history.
/// </summary>
[TestClass]
public sealed class FileOperationServicePlacesTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
	private readonly UndoTracker _tracker = new();

	[TestMethod]
	public async Task AnOperation_NamesWhereTheItemWasAndWhereItWent()
	{
		(FileOperationService service, UndoHistory history) = Create(FileNamePolicy.Linux);

		await CreateFileAsync(service, "src/a.txt", "ada");
		_ = await service.RenameAsync(Path.Combine(_tree.Root, "src", "a.txt"), "b.txt", "ada");

		string root = TestPaths.Root.Replace(Path.DirectorySeparatorChar, '/').Trim('/');

		Assert.AreSequenceEqual([$"{root}/src/a.txt", $"{root}/src/b.txt"], history.NextUndo?.Places.Paths ?? []);
	}

	[TestMethod]
	public async Task AnAuthor_UndoesPastTheOperationOfAnotherOnOtherPaths()
	{
		(FileOperationService service, UndoHistory history) = Create(FileNamePolicy.Windows);

		await CreateFileAsync(service, "a.txt", "ada");
		await CreateFileAsync(service, "b.txt", "grace");

		UndoResult undone = await history.ForAuthor("ada").UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreSequenceEqual(["b.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task AnOperationInAGroup_BelongsToTheAuthorOfTheGroup()
	{
		(FileOperationService service, UndoHistory history) = Create(FileNamePolicy.Windows);

		using (_tracker.BeginGroup("Operation", "ada"))
			await CreateFileAsync(service, "a.txt", "grace");

		Assert.AreSequenceEqual(["ada"], history.NextUndo?.Authors ?? []);
	}

	[TestMethod]
	public async Task ABlankAuthor_IsRefusedBeforeAnythingRuns()
	{
		(FileOperationService service, _) = Create(FileNamePolicy.Windows);
		string file = _tree.AddFile("a.txt");

		foreach (Func<Task> runAsync in new Func<Task>[]
		{
			() => service.CreateAsync(_tree.Root, "b.txt", isFolder: false, author: " "),
			() => service.RenameAsync(file, "b.txt", author: " "),
			() => service.TransferAsync([file], _tree.Root, FileTransferMode.Copy, author: " "),
			() => service.DeleteAsync([file], author: " "),
		})
		{
			ArgumentException exception = await Assert.ThrowsExactlyAsync<ArgumentException>(runAsync);

			Assert.AreEqual("author", exception.ParamName);
		}

		Assert.AreSequenceEqual(["a.txt"], [.. _tree.Paths()]);
	}

	[TestMethod]
	public async Task ACreatedFolder_StaysWhileAnotherAuthorHasAFileInIt()
	{
		(FileOperationService service, UndoHistory history) = Create(FileNamePolicy.Windows);

		_ = await service.CreateAsync(_tree.Root, "src", isFolder: true, "ada");
		await CreateFileAsync(service, "src/a.txt", "grace");

		UndoResult undone = await history.ForAuthor("ada").UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undone.Outcome);
		Assert.AreSequenceEqual(["grace"], undone.BlockingStep?.Authors ?? []);
	}

	[TestMethod]
	public async Task PathsThatDifferInCase_AreOnePlaceOnlyWhereTheFileSystemIgnoresCase()
	{
		foreach ((FileNamePolicy policy, UndoOutcome expected) in new[] { (FileNamePolicy.Windows, UndoOutcome.Refused), (FileNamePolicy.Linux, UndoOutcome.Applied) })
		{
			FakeWritableFileTree tree = new(TestPaths.Root, ignoreCase: policy.PathComparison.IgnoreCase);
			UndoHistory history = _tracker.CreateHistory(policy);
			FileOperationService service = new(fileSystem: tree, namePolicy: policy, history: history);

			_ = await service.CreateAsync(tree.Root, "Src", isFolder: true, "ada");

			if (!policy.PathComparison.IgnoreCase)
				_ = tree.AddFolder("src");

			_ = await service.CreateAsync(Path.Combine(tree.Root, "src"), "a.txt", isFolder: false, "grace");

			UndoResult undone = await history.ForAuthor("ada").UndoAsync();

			Assert.AreEqual(expected, undone.Outcome, undone.Message);
		}
	}

	private (FileOperationService Service, UndoHistory History) Create(FileNamePolicy policy)
	{
		UndoHistory history = _tracker.CreateHistory("files");
		return (new FileOperationService(fileSystem: _tree, namePolicy: policy, history: history), history);
	}

	private async Task CreateFileAsync(FileOperationService service, string path, string author)
	{
		FileOperationResult result = await service.CreateAsync(_tree.Root, path, isFolder: false, author);
		Assert.IsTrue(result.Succeeded, result.Message);
	}
}
