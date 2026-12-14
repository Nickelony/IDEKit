using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.Toolkit.FileWatching;

namespace Nickelony.CodeKit.Documents.Tests;

public sealed partial class FileReloadCoordinatorTests
{
	[TestMethod]
	public async Task QueueFileChanges_ABatchOfCreatedChangedAndDeletedFiles_LetsThePassReloadTheCreatedAndChangedOnes()
	{
		var reloadedPaths = new List<string>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				reloadedPaths.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		var batch = new FileChangeBatch([
			new FileChange(Script("created.txt"), FileChangeKind.Created),
			new FileChange(Script("changed.txt"), FileChangeKind.Changed),
			new FileChange(Script("deleted.txt"), FileChangeKind.Deleted),
		]);

		coordinator.QueueFileChanges(batch);

		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("created.txt"), Script("changed.txt")], [.. reloadedPaths]);
	}

	[TestMethod]
	public void QueueFileChanges_ABatch_QueuesTheCreatedAndChangedPathsWithoutStartingAPass()
	{
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath => CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded))
		);

		coordinator.QueueFileChanges(
			new FileChangeBatch(
				[
					new FileChange(Script("a.txt"), FileChangeKind.Changed),
					new FileChange(Script("b.txt"), FileChangeKind.Deleted),
					new FileChange(Script("c.txt"), FileChangeKind.Created),
				]
			)
		);

		Assert.AreEqual(2, coordinator.PendingFileCount);
		Assert.IsFalse(coordinator.IsRunning);
	}

	[TestMethod]
	public void QueueFileChanges_ANullArgument_Throws()
	{
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath => CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => coordinator.QueueFileChanges(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => FileReloadCoordinatorExtensions.QueueFileChanges<string>(null!, new FileChangeBatch([])));
	}

	[TestMethod]
	public async Task QueueFileChanges_ARenamedFile_ReloadsTheNewPathAndNotTheOldOne()
	{
		var reloadedPaths = new List<string>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				reloadedPaths.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFileChanges(new FileChangeBatch([new FileChange(Script("new.txt"), FileChangeKind.Renamed, Script("old.txt"))]));

		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("new.txt")], [.. reloadedPaths]);
	}
}
