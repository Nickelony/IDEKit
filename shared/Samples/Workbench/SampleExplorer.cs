using System.IO;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileOperations;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;
using Nickelony.Toolkit.Undo;

namespace Nickelony.Samples;

/// <summary>
/// The file tree of the sample folder: the source, the operations and the controller that the explorer
/// of a window shows.
/// </summary>
/// <remarks>
/// The filter of <see cref="SampleFileVisibility"/> keeps the hidden entries, whose names start with a dot,
/// and the files of other kinds out of the tree, the way an editor hides its tool folders, or shows them dimmed.
/// A file that the nesting rules name, such as <c>Counter.razor.cs</c> or <c>util.test.lua</c>, is a child row
/// of its source file. The tree reloads the folders that its own operations change, and <see cref="Refresh"/> reloads
/// every folder that is open after a change on disk.
/// </remarks>
internal sealed class SampleExplorer : IDisposable
{
	/// <summary>The key of the undo history of the tree in the tracker of the workbench.</summary>
	internal const string HistoryKey = "explorer";

	// The default rules and one of the sample's own: a Lua test file nests under its module.
	private static readonly FileNestingPolicy s_nesting = new([
		.. FileNestingPolicy.DefaultRules,
		new FileNestingRule("*.lua", ["${capture}.test.lua"]),
	]);

	private readonly IDisposable _follow;
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<Exception> _reportFault;

	private string? _pendingReveal;
	private Action<int>? _pendingRevealed;

	/// <param name="rootFolderPath">The folder the tree shows.</param>
	/// <param name="visibility">Decides which entries of the folder show, dim or stay out.</param>
	/// <param name="fileSystem">The disk the tree reads and the operations change.</param>
	/// <param name="participants">Follow each step of an operation in the rest of the workbench.</param>
	/// <param name="trash">Receives the deleted entries, so a delete can be undone.</param>
	/// <param name="history">
	/// Records the operations of the tree, so they undo and redo in the order the workbench made them.
	/// </param>
	/// <param name="hub">Holds the drag that starts in this tree for the other trees of the window.</param>
	/// <param name="dispatcher">
	/// Brings the reload that an operation raises on a pool thread back to the UI thread.
	/// </param>
	/// <param name="reportFault">Receives the fault of a callback that the tree contains.</param>
	internal SampleExplorer(
		string rootFolderPath,
		SampleFileVisibility visibility,
		IWritableFileTreeFileSystem fileSystem,
		IReadOnlyList<IFileOperationParticipant> participants,
		IFileTrash trash,
		UndoHistory history,
		DragHub hub,
		IUiDispatcher dispatcher,
		Action<Exception> reportFault
	)
	{
		RootFolderPath = rootFolderPath;

		_dispatcher = dispatcher;
		_reportFault = reportFault;

		Source = new FileTreeSource(rootFolderPath, fileSystem, new FileTreeSourceOptions { EntryFilter = visibility.Filter, Nesting = s_nesting });

		// The sample folder may be copied to another system, so a name has to be valid on all of them.
		Service = new FileOperationService(
			fileSystem,
			namePolicy: FileNamePolicy.Portable,
			participants,
			ConflictResolver,
			history,
			trash,
			nesting: s_nesting
		);

		_follow = Source.Follow(Service);

		Source.FileWatchFailed += HandleFileWatchFailed;

		var policy = new FileTreePolicy(Service, Source) { ConfirmMoveAsync = ConfirmMoveIfAskedAsync };

		Controller = new TreeListController<FileTreeItem, string>(
			Source,
			hooks: new TreeListControllerHooks<FileTreeItem> { DescribeItem = item => item.Describe() },
			editPolicy: policy,

			options: TreeListControllerOptions.Default with
			{
				LoadingText = "Reading the folder...",
				ErrorText = "The folder could not be read",
			},

			dispatcher: dispatcher,
			reportFault: reportFault
		);

		Coordinator = new TreeListDragCoordinator<FileTreeItem, string>(
			Controller,
			hub,
			sourcePolicy: policy,
			dropPolicy: policy,
			reportFault: reportFault
		);
	}

	internal string RootFolderPath { get; }

	/// <summary>Settles the name conflicts of a move or a copy; the window gives it the question to ask.</summary>
	internal SampleConflictResolver ConflictResolver { get; } = new();

	/// <summary>
	/// Asks the user whether a drag may move entries; the window gives it the dialog, and the move goes ahead
	/// while no window answers.
	/// </summary>
	internal Func<FileMoveRequest, Task<bool>>? ConfirmMoveAsync { get; set; }

	/// <summary>
	/// Whether a drag that moves entries asks first; the window turns it off when the user chooses
	/// not to be asked again.
	/// </summary>
	/// <remarks>
	/// The choice lasts for the session. A host that keeps it in its settings sets this when it starts.
	/// </remarks>
	internal bool AskBeforeMove { get; set; } = true;

	/// <summary>
	/// Cuts, copies and pastes the entries through the clipboard of the system,
	/// or <see langword="null"/> until <see cref="UseClipboard"/> gave it one.
	/// </summary>
	internal FileClipboardService? Clipboard { get; private set; }

	internal FileTreeSource Source { get; }

	/// <summary>Creates, renames, moves, copies and deletes the entries of the tree, and undoes them.</summary>
	internal FileOperationService Service { get; }

	internal TreeListController<FileTreeItem, string> Controller { get; }

	internal TreeListDragCoordinator<FileTreeItem, string> Coordinator { get; }

	/// <summary>
	/// Gives the explorer the clipboard of the system, which only the window can build, because it belongs
	/// to its toolkit.
	/// </summary>
	/// <param name="clipboard">The clipboard that cut, copy and paste read and fill.</param>
	internal void UseClipboard(IFileClipboard clipboard) => Clipboard = new FileClipboardService(Service, Source, clipboard);

	/// <summary>
	/// The path of the entry that the user last selected, or <see langword="null"/> when nothing is selected.
	/// </summary>
	internal string? SelectedPath => Controller.SelectedKeys.Count > 0 ? Controller.SelectedKeys[^1] : null;

	/// <summary>
	/// The paths of the selected entries in the order of their rows, without an entry whose folder is selected too.
	/// </summary>
	internal IReadOnlyList<string> SelectedRootPaths => [.. Controller.GetSelectedRoots().Select(row => row.Key)];

	/// <summary>
	/// The folder a new entry goes into: the selected folder, the folder of the selected file,
	/// nested or not, or the sample folder.
	/// </summary>
	internal string SelectedFolder
	{
		get
		{
			IReadOnlyList<TreeListRowSnapshot<FileTreeItem, string>> selected = Controller.GetSelectedRows();

			if (selected.Count == 0)
				return RootFolderPath;

			TreeListRowSnapshot<FileTreeItem, string> last = selected[^1];

			return last.Item.IsDirectory ? last.Key : Path.GetDirectoryName(last.Key) ?? RootFolderPath;
		}
	}

	/// <summary>Opens the inline box of a new file or folder in <see cref="SelectedFolder"/>.</summary>
	/// <param name="isFolder">Whether the entry is a folder.</param>
	/// <returns><see langword="true"/> when the box opened.</returns>
	internal Task<bool> BeginCreateAsync(bool isFolder)
	{
		return Source.KeyComparer.Equals(SelectedFolder, Source.RootFolderPath)
			? Controller.BeginCreateInRootAsync(isFolder)
			: Controller.BeginCreateAsync(SelectedFolder, isFolder);
	}

	/// <summary>
	/// Names a move in the words of the question before it: the first entry, how many more follow, and the folder
	/// that receives them.
	/// </summary>
	internal static string DescribeMove(FileMoveRequest request)
	{
		string folder = Path.GetFileName(request.DestinationFolderPath) is { Length: > 0 } name ? name : request.DestinationFolderPath;
		string first = Path.GetFileName(request.SourcePaths[0]);

		return request.SourcePaths.Count == 1 ? $"Move {first} to {folder}?" : $"Move {first} and {request.SourcePaths.Count - 1} more to {folder}?";
	}

	/// <summary>
	/// Whether the filter on type matches the characters of a text in order, as the quick open does, instead of holding
	/// the text whole.
	/// </summary>
	internal bool UsesFuzzyFilter => Controller.FilterMode == TreeListFilterMode.Fuzzy;

	/// <summary>Changes the filter on type from the substring match to the fuzzy match, or back.</summary>
	internal void ToggleFuzzyFilter() => Controller.SetFilterMode(UsesFuzzyFilter ? TreeListFilterMode.Substring : TreeListFilterMode.Fuzzy);

	/// <summary>Reloads every folder of the tree that is open from disk.</summary>
	internal void Refresh() => Source.Refresh();

	/// <summary>Tells whether a path is inside the sample folder, so the tree can show it.</summary>
	/// <remarks>
	/// A path outside, such as a definition in a library of a language server, is not.
	/// </remarks>
	internal bool Contains(string path) =>
		path.StartsWith(RootFolderPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Opens the folders above a file and selects its row, as the explorer of an editor reveals the active file.
	/// </summary>
	/// <returns>The index of the row, or -1 when the file is outside the tree or did not appear.</returns>
	internal async Task<int> RevealAsync(string path)
	{
		if (!Contains(path))
			return -1;

		if (Source.KeyComparer.Equals(SelectedPath ?? string.Empty, path))
			return Controller.FindRowIndex(path);

		return await Controller.RevealAsync(Source.GetAncestorKeys(path), path);
	}

	/// <summary>
	/// Reveals a file once the UI thread has no work of a higher priority, so the tabs that a tab change passes
	/// through leave the tree alone.
	/// </summary>
	/// <param name="path">The file to reveal.</param>
	/// <param name="revealed">Receives the row of the file, when the tree has one.</param>
	/// <remarks>
	/// A request that arrives before the earlier one ran replaces it.
	/// </remarks>
	internal void RequestReveal(string path, Action<int> revealed)
	{
		bool isQueued = _pendingReveal is not null;

		_pendingReveal = path;
		_pendingRevealed = revealed;

		if (!isQueued)
			_dispatcher.Post(() => _ = RunRevealAsync(), UiDispatcherPriority.Background);
	}

	/// <summary>Toggles each activated folder, as a double click on a folder of any explorer does.</summary>
	/// <param name="paths">The entries the user activated.</param>
	/// <returns>The activated files, which the window opens.</returns>
	internal IReadOnlyList<string> Activate(IReadOnlyList<string> paths)
	{
		List<string> files = [];

		foreach (string path in paths)
		{
			if (Directory.Exists(path))
			{
				if (Controller.FindRowIndex(path) is >= 0 and var row)
					Controller.ToggleRow(row);
			}
			else if (File.Exists(path))
			{
				files.Add(path);
			}
		}

		return files;
	}

	/// <summary>Undoes the last operation of the tree.</summary>
	/// <returns>A sentence for the status bar.</returns>
	internal async Task<string> UndoAsync() => Describe("Undo", await Service.History.UndoAsync());

	/// <summary>Does the last undone operation again.</summary>
	/// <returns>A sentence for the status bar.</returns>
	internal async Task<string> RedoAsync() => Describe("Redo", await Service.History.RedoAsync());

	private Task<bool> ConfirmMoveIfAskedAsync(FileMoveRequest request, CancellationToken cancellationToken) =>
		AskBeforeMove && ConfirmMoveAsync is { } askAsync ? askAsync(request) : Task.FromResult(true);

	private async Task RunRevealAsync()
	{
		string path = _pendingReveal!;
		Action<int> revealed = _pendingRevealed!;

		_pendingReveal = null;
		_pendingRevealed = null;

		try
		{
			if (await RevealAsync(path) is >= 0 and var row)
				revealed(row);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_reportFault(exception);
		}
	}

	// The workbench reloads the tree itself when its workspace watcher reports a change, so a failure of the watcher of the source needs no recovery
	// here; it is reported like any other contained fault.
	private void HandleFileWatchFailed(object? sender, FileWatchFailedEventArgs e) => _reportFault(e.Error);

	private static string Describe(string verb, UndoResult result) =>
		result.Outcome == UndoOutcome.Applied ? $"{verb}: {result.Description}" : $"{verb}: {result.Message ?? "nothing to do"}";

	public void Dispose()
	{
		Source.FileWatchFailed -= HandleFileWatchFailed;

		_follow.Dispose();
		Coordinator.Dispose();
		Controller.Dispose();
		Source.Dispose();
	}
}
