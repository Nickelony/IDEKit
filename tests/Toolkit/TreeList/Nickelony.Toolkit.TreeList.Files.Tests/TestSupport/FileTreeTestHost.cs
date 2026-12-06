namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// Wires a file tree the way a host does: a source over an in-memory disk, a service, a policy,
/// a controller and a coordinator.
/// </summary>
internal sealed class FileTreeTestHost : IDisposable
{
	public FileTreeTestHost(
		FileTreeSourceOptions? options = null,
		IFileConflictResolver? resolver = null,
		Func<FileMoveRequest, CancellationToken, Task<bool>>? confirmMoveAsync = null,
		Func<FileRenameRequest, CancellationToken, Task<bool>>? confirmRenameAsync = null,
		FileNestingPolicy? nesting = null,
		FileNamePolicy? namePolicy = null,
		FileOperationMessages? messages = null,
		DragOptions? dragOptions = null
	)
	{
		Tree = new FakeWritableFileTree(TestPaths.Root, ignoreCase: true);
		Source = new FileTreeSource(Tree.Root, Tree, options ?? FileTreeSourceOptions.Default with { CompactFolders = false });

		Service = new FileOperationService(
			fileSystem: Tree,
			namePolicy: namePolicy ?? FileNamePolicy.Windows,
			participants: null,
			conflictResolver: resolver,
			nesting: nesting,
			messages: messages
		);

		Follow = Source.Follow(Service);
		Policy = new FileTreePolicy(Service, Source) { ConfirmMoveAsync = confirmMoveAsync, ConfirmRenameAsync = confirmRenameAsync };

		Controller = new TreeListController<FileTreeItem, string>(
			Source,
			hooks: new TreeListControllerHooks<FileTreeItem> { DescribeItem = item => item.Describe() },
			editPolicy: Policy,
			dispatcher: new SynchronizationContextDispatcher(),
			reportFault: Faults.Add
		);

		Hub = new DragHub();

		Coordinator = new TreeListDragCoordinator<FileTreeItem, string>(
			Controller,
			Hub,
			sourcePolicy: Policy,
			dropPolicy: Policy,
			options: dragOptions is null ? null : TreeListDragCoordinatorOptions.Default with { Drag = dragOptions },
			reportFault: Faults.Add
		);
	}

	public FakeWritableFileTree Tree { get; }

	public FileTreeSource Source { get; }

	public FileOperationService Service { get; }

	public FileTreePolicy Policy { get; }

	public TreeListController<FileTreeItem, string> Controller { get; }

	public DragHub Hub { get; }

	public TreeListDragCoordinator<FileTreeItem, string> Coordinator { get; }

	public List<Exception> Faults { get; } = [];

	private IDisposable Follow { get; }

	public string[] Labels() =>
		[.. Controller.GetRows(0, Controller.RowCount).Select(row => row.Kind == TreeListRowKind.Placeholder ? "<new>" : row.Descriptor.Label)];

	public Task WaitForRowsAsync(params string[] expected)
	{
		return TestPolling.UntilOnCallerContextAsync(
			() => Labels().SequenceEqual(expected),
			TestPolling.DefaultTimeout,
			$"Expected rows [{string.Join(", ", expected)}] but saw [{string.Join(", ", Labels())}]."
		);
	}

	public void Dispose()
	{
		Follow.Dispose();
		Coordinator.Dispose();
		Controller.Dispose();
		Source.Dispose();
	}
}
