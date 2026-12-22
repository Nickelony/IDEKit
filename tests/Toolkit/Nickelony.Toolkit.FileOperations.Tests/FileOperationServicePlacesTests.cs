namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>Covers the paths that an operation names as its places, by which several authors undo in one history.</summary>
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
		await RenameAsync(service, "src/a.txt", "b.txt", "ada");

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
	public async Task ACreatedFolder_StaysWhileAnotherAuthorHasAFileInIt()
	{
		(FileOperationService service, UndoHistory history) = Create(FileNamePolicy.Windows);

		_ = await RunAsync("ada", () => service.CreateAsync(_tree.Root, "src", isFolder: true));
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

			_ = await RunAsync("ada", () => service.CreateAsync(tree.Root, "Src", isFolder: true));

			if (!policy.PathComparison.IgnoreCase)
				_ = tree.AddFolder("src");

			_ = await RunAsync("grace", () => service.CreateAsync(Path.Combine(tree.Root, "src"), "a.txt", isFolder: false));

			UndoResult undone = await history.ForAuthor("ada").UndoAsync();

			Assert.AreEqual(expected, undone.Outcome, undone.Message);
		}
	}

	private (FileOperationService Service, UndoHistory History) Create(FileNamePolicy policy)
	{
		UndoHistory history = _tracker.CreateHistory("files");
		return (new FileOperationService(fileSystem: _tree, namePolicy: policy, history: history), history);
	}

	private Task CreateFileAsync(FileOperationService service, string path, string author) =>
		RunAsync(author, () => service.CreateAsync(_tree.Root, path, isFolder: false));

	private Task RenameAsync(FileOperationService service, string path, string newName, string author) =>
		RunAsync(author, () => service.RenameAsync(Path.Combine(_tree.Root, path), newName));

	private async Task<FileOperationResult> RunAsync(string author, Func<Task<FileOperationResult>> runAsync)
	{
		using UndoGroup group = _tracker.BeginGroup("Operation", author);
		FileOperationResult result = await runAsync();

		Assert.IsTrue(result.Succeeded, result.Message);
		return result;
	}
}
