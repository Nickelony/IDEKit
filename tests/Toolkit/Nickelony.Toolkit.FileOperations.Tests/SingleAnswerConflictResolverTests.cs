namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class SingleAnswerConflictResolverTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private static FileConflict[] CreateConflicts(int count) =>
		[.. Enumerable.Range(0, count).Select(index => new FileConflict($"source{index}", $"destination{index}", DestinationIsDirectory: false))];

	[TestMethod]
	[DataRow(1, FileConflictPolicy.Skip)]
	[DataRow(3, FileConflictPolicy.Overwrite)]
	[DataRow(5, FileConflictPolicy.KeepBoth)]
	public async Task ResolveAsync_GivesEveryConflictTheOneAnswer(int count, FileConflictPolicy answer)
	{
		var resolver = new SingleAnswerConflictResolver((_, _) => Task.FromResult(answer));

		IReadOnlyList<FileConflictPolicy> answers = await resolver.ResolveAsync(CreateConflicts(count), CancellationToken.None);

		Assert.HasCount(count, answers);
		Assert.IsTrue(answers.All(each => each == answer));
	}

	[TestMethod]
	public async Task ResolveAsync_AsksTheCallbackOnceWithAllTheConflictsAndTheToken()
	{
		FileConflict[] conflicts = CreateConflicts(3);
		using var source = new CancellationTokenSource();

		var asked = new List<(IReadOnlyList<FileConflict> Conflicts, CancellationToken Token)>();

		var resolver = new SingleAnswerConflictResolver(
			(askedConflicts, token) =>
			{
				asked.Add((askedConflicts, token));
				return Task.FromResult(FileConflictPolicy.Skip);
			}
		);

		_ = await resolver.ResolveAsync(conflicts, source.Token);

		(IReadOnlyList<FileConflict> Conflicts, CancellationToken Token) call = Assert.ContainsSingle(asked);

		Assert.AreSame(conflicts, call.Conflicts);
		Assert.AreEqual(source.Token, call.Token);
	}

	[TestMethod]
	public async Task ResolveAsync_RunsTheCallbackOnTheThreadOfTheCaller()
	{
		int callerThread = Environment.CurrentManagedThreadId;
		int callbackThread = -1;

		var resolver = new SingleAnswerConflictResolver(
			(_, _) =>
			{
				callbackThread = Environment.CurrentManagedThreadId;
				return Task.FromResult(FileConflictPolicy.Skip);
			}
		);

		_ = await resolver.ResolveAsync(CreateConflicts(1), CancellationToken.None);

		Assert.AreEqual(callerThread, callbackThread);
	}

	[TestMethod]
	public async Task ResolveAsync_WhenTheCallbackAnswersCancel_CancelsTheOperation()
	{
		var resolver = new SingleAnswerConflictResolver((_, _) => Task.FromResult(FileConflictPolicy.Cancel));
		FileOperationService service = new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, conflictResolver: resolver);

		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");

		FileOperationResult result = await service.TransferAsync([file], target, FileTransferMode.Move);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(result.CompletedSteps);
	}

	[TestMethod]
	public async Task TransferAsync_WithTheResolver_AsksOnceAndAppliesTheAnswerToEveryConflict()
	{
		int asked = 0;

		var resolver = new SingleAnswerConflictResolver(
			(conflicts, _) =>
			{
				asked++;
				Assert.HasCount(2, conflicts);

				return Task.FromResult(FileConflictPolicy.Skip);
			}
		);

		FileOperationService service = new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, conflictResolver: resolver);

		string a = _tree.AddFile("a.txt");
		string b = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");

		_ = _tree.AddFile("target/a.txt");
		_ = _tree.AddFile("target/b.txt");

		FileOperationResult result = await service.TransferAsync([a, b], target, FileTransferMode.Move);

		Assert.AreEqual(1, asked);
		Assert.IsEmpty(result.CompletedSteps);
		Assert.Contains("a.txt", _tree.Paths());
		Assert.Contains("b.txt", _tree.Paths());
	}

	[TestMethod]
	public async Task ResolveAsync_WithAnEmptyList_AnswersWithAnEmptyListAndAsksNobody()
	{
		int asked = 0;

		var resolver = new SingleAnswerConflictResolver(
			(_, _) =>
			{
				asked++;
				return Task.FromResult(FileConflictPolicy.Skip);
			}
		);

		IReadOnlyList<FileConflictPolicy> answers = await resolver.ResolveAsync(CreateConflicts(0), CancellationToken.None);

		Assert.IsEmpty(answers);
		Assert.AreEqual(0, asked);
	}

	[TestMethod]
	public void Constructor_WithoutACallback_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new SingleAnswerConflictResolver(null!));

	[TestMethod]
	public async Task ResolveAsync_WithNullConflicts_Throws()
	{
		var resolver = new SingleAnswerConflictResolver((_, _) => Task.FromResult(FileConflictPolicy.Skip));

		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await resolver.ResolveAsync(null!, CancellationToken.None));
	}
}
