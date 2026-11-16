namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// Builds a solution view from the public members of the package: a source of several
/// project folders that reads each with its own <see cref="FileTreeSource"/>, a key that names the project
/// of a row, group rows that no folder stands behind, and one <see cref="FileOperationService"/> that moves a file
/// between the projects.
/// </summary>
[TestClass]
public sealed class SolutionViewSpikeTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

	private static DropHit Over(int row) => new(ItemIndex: row, Fraction: 0.5, Offset: 10.0, SegmentIndex: -1);

	[TestMethod]
	public async Task TheSameFileInTwoProjects_HasTwoRowsAndTwoKeys()
	{
		using SolutionHost host = new();
		_ = host.Tree.AddFile("libs/core/Core.cs");

		host.Source.SetStructure([host.Project("Core", "libs/core"), host.Project("Libs", "libs")]);

		await host.WaitForRowsAsync("Core", "Libs");
		await host.Controller.ExpandAsync(host.Key("Core", "libs/core"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs/core"));
		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core", "Core.cs");

		SolutionKey inCore = host.Key("Core", "libs/core/Core.cs");
		SolutionKey inLibs = host.Key("Libs", "libs/core/Core.cs");

		Assert.AreNotEqual(inCore, inLibs);
		Assert.IsFalse(host.Source.KeyComparer.Equals(inCore, inLibs));
		Assert.AreEqual(1, host.Controller.FindRowIndex(inCore));
		Assert.AreEqual(4, host.Controller.FindRowIndex(inLibs));
	}

	[TestMethod]
	public async Task TheStateOfOneRowOfAFile_LeavesTheRowOfTheSameFileInTheOtherProjectAlone()
	{
		using SolutionHost host = new();
		_ = host.Tree.AddFile("libs/core/Core.cs");

		host.Source.SetStructure([host.Project("Core", "libs/core"), host.Project("Libs", "libs")]);

		await host.Controller.ExpandAsync(host.Key("Core", "libs/core"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs/core"));
		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core", "Core.cs");

		host.Controller.SelectKeys([host.Key("Core", "libs/core/Core.cs")]);

		Assert.IsTrue(host.Controller.GetRows(0, host.Controller.RowCount)[1].IsSelected);
		Assert.IsFalse(host.Controller.GetRows(0, host.Controller.RowCount)[4].IsSelected);

		host.Controller.SelectKeys([host.Key("Core", "libs/core/Core.cs"), host.Key("Libs", "libs/core/Core.cs")]);

		Assert.HasCount(2, host.Controller.SelectedKeys);

		host.Controller.Collapse(host.Key("Libs", "libs/core"));

		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core");
		Assert.AreSequenceEqual([host.Key("Core", "libs/core/Core.cs")], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task ADroppedFile_MovesToAnotherProjectAndTheSelectionFollowsIt()
	{
		using SolutionHost host = new();

		_ = host.Tree.AddFile("app/src/Program.cs");
		_ = host.Tree.AddFile("libs/core/Core.cs");

		host.Source.SetStructure([host.Project("App", "app"), host.Project("Core", "libs/core")]);

		await host.Controller.ExpandAsync(host.Key("App", "app"));
		await host.Controller.ExpandAsync(host.Key("App", "app/src"));
		await host.WaitForRowsAsync("App", "src", "Program.cs", "Core");

		TransferResult result = await host.DropSelectionAsync(row: 2, target: 3);

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.IsTrue(host.Tree.Paths().Contains("libs/core/Program.cs"));
		Assert.IsFalse(host.Tree.Paths().Contains("app/src/Program.cs"));

		await host.WaitForRowsAsync("App", "src", "Core", "Core.cs", "Program.cs");
		Assert.AreSequenceEqual([host.Key("Core", "libs/core/Program.cs")], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task ADroppedFolder_KeepsItsExpandedSubfoldersInTheProjectThatReceivesIt()
	{
		using SolutionHost host = new();

		_ = host.Tree.AddFile("app/src/Program.cs");
		_ = host.Tree.AddFile("app/src/util/Util.cs");
		_ = host.Tree.AddFile("libs/core/Core.cs");

		host.Source.SetStructure([host.Project("App", "app"), host.Project("Core", "libs/core")]);

		await host.Controller.ExpandAsync(host.Key("App", "app"));
		await host.Controller.ExpandAsync(host.Key("App", "app/src"));
		await host.Controller.ExpandAsync(host.Key("App", "app/src/util"));
		await host.WaitForRowsAsync("App", "src", "util", "Util.cs", "Program.cs", "Core");

		TransferResult result = await host.DropSelectionAsync(row: 1, target: 5);

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

		await host.WaitForRowsAsync("App", "Core", "src", "util", "Util.cs", "Program.cs", "Core.cs");
		Assert.AreSequenceEqual([host.Key("Core", "libs/core/src")], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task AChangeOfTheStructure_KeepsTheExpandStateOfTheRowsThatSurviveIt()
	{
		using SolutionHost host = new();

		_ = host.Tree.AddFile("app/src/Program.cs");
		_ = host.Tree.AddFile("libs/core/Core.cs");
		_ = host.Tree.AddFile("docs/readme.md");

		host.Source.SetStructure([host.Project("App", "app"), host.Project("Core", "libs/core")]);

		await host.Controller.ExpandAsync(host.Key("App", "app"));
		await host.Controller.ExpandAsync(host.Key("App", "app/src"));
		await host.Controller.ExpandAsync(host.Key("Core", "libs/core"));
		await host.WaitForRowsAsync("App", "src", "Program.cs", "Core", "Core.cs");

		host.Source.SetStructure([
			SolutionHost.Group("Libraries", host.Project("Core", "libs/core")),
			host.Project("App", "app"),
			host.Project("Docs", "docs"),
		]);

		await host.WaitForRowsAsync("Libraries", "App", "src", "Program.cs", "Docs");
		await host.Controller.ExpandAsync(SolutionHost.Group("Libraries").Key);
		await host.WaitForRowsAsync("Libraries", "Core", "Core.cs", "App", "src", "Program.cs", "Docs");
	}

	[TestMethod]
	public async Task TheFilter_FindsAFileInEveryProjectThatHoldsIt()
	{
		using SolutionHost host = new();

		_ = host.Tree.AddFile("libs/core/Core.cs");
		_ = host.Tree.AddFile("libs/shared/Util.cs");

		host.Source.SetStructure([SolutionHost.Group("Libraries", host.Project("Core", "libs/core")), host.Project("Libs", "libs")]);

		host.Controller.BeginFilter();
		host.Controller.SetFilterText("core.cs");

		await host.WaitForRowsAsync("Libraries", "Core", "Core.cs", "Libs", "core", "Core.cs");
	}

	[TestMethod]
	public async Task AFilterSwitchOfOneProject_ReloadsThatProjectOnlyAndKeepsTheOpenFolders()
	{
		using SolutionHost host = new();

		bool showsNotes = false;

		var coreFilter = new FileTreeEntryFilter(
			(entry, _) =>
				entry.Name.EndsWith(".md", StringComparison.Ordinal) && !Volatile.Read(ref showsNotes)
					? FileTreeEntryVisibility.Hidden
					: FileTreeEntryVisibility.Shown
		);

		_ = host.Tree.AddFile("libs/core/Core.cs");
		_ = host.Tree.AddFile("libs/core/Core.md");

		host.Source.SetStructure([host.Project("Core", "libs/core", coreFilter), host.Project("Libs", "libs")]);

		await host.Controller.ExpandAsync(host.Key("Core", "libs/core"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs/core"));
		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core", "Core.cs", "Core.md");

		host.Controller.SelectKeys([host.Key("Libs", "libs/core/Core.md")]);

		Volatile.Write(ref showsNotes, true);
		coreFilter.Invalidate();

		await host.WaitForRowsAsync("Core", "Core.cs", "Core.md", "Libs", "core", "Core.cs", "Core.md");

		Assert.AreSequenceEqual([host.Key("Libs", "libs/core/Core.md")], [.. host.Controller.SelectedKeys]);

		Volatile.Write(ref showsNotes, false);
		coreFilter.Invalidate();

		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core", "Core.cs", "Core.md");

		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public async Task AWatcherBatchOfOneProject_ReloadsTheRowsOfThatProjectOnly()
	{
		using SolutionHost host = new();
		_ = host.Tree.AddFile("libs/core/Core.cs");

		host.Source.SetStructure([host.Project("Core", "libs/core"), host.Project("Libs", "libs")]);

		await host.Controller.ExpandAsync(host.Key("Core", "libs/core"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs"));
		await host.Controller.ExpandAsync(host.Key("Libs", "libs/core"));
		await host.WaitForRowsAsync("Core", "Core.cs", "Libs", "core", "Core.cs");

		string added = host.Tree.AddFile("libs/core/Added.cs");
		FileChangeBatch batch = new([new FileChange(added, FileChangeKind.Created)]);

		await host.Source.GetProject("Core").HandleBatchAsync(batch, CancellationToken.None);
		await host.WaitForRowsAsync("Core", "Added.cs", "Core.cs", "Libs", "core", "Core.cs");

		await host.Source.GetProject("Libs").HandleBatchAsync(batch, CancellationToken.None);
		await host.WaitForRowsAsync("Core", "Added.cs", "Core.cs", "Libs", "core", "Added.cs", "Core.cs");
	}

	// The key of a row: the project that shows the item and the path of the item, or no project and the name of a group.
	private readonly record struct SolutionKey(string? ProjectId, string Path);

	private sealed record Entry(string Name, string? RootFolder = null, IReadOnlyList<Entry>? Members = null, FileTreeEntryFilter? EntryFilter = null)
	{
		public SolutionKey Key => new(ProjectId: null, Name);
	}

	// A group, which no folder stands behind, or an item of the folder of a project; the root item of the folder is the row of the project.
	private sealed record SolutionItem(string? ProjectId, string Name, FileTreeItem? File, IReadOnlyList<Entry>? Members = null)
	{
		public TreeListItemDescriptor Describe() =>
			File is null ? new TreeListItemDescriptor(Name) { IconKey = "group", IsContainer = true } : File.Describe() with { Label = Name };
	}

	private sealed class SolutionKeyComparer(IEqualityComparer<string> paths) : IEqualityComparer<SolutionKey>
	{
		public bool Equals(SolutionKey x, SolutionKey y) =>
			string.Equals(x.ProjectId, y.ProjectId, StringComparison.Ordinal) && paths.Equals(x.Path, y.Path);

		public int GetHashCode(SolutionKey key) => HashCode.Combine(key.ProjectId, paths.GetHashCode(key.Path));
	}

	// The tree list source of the solution: the structure that the host describes, and the folder of each project read by a file tree source.
	private sealed class SolutionSource
		: ITreeListSource<SolutionItem, SolutionKey>,
			ITreeListAncestorSource<SolutionKey>,
			ITreeListFilterSource<SolutionKey>,
			IDisposable
	{
		private static readonly FileTreeSourceOptions s_projectOptions = FileTreeSourceOptions.Default with
		{
			ShowRoot = true,
			CompactFolders = false,
		};

		private readonly FakeWritableFileTree _tree;
		private readonly FileOperationService _service;
		private readonly Dictionary<string, FileTreeSource> _projects = new(StringComparer.Ordinal);
		private readonly Dictionary<string, FileTreePolicy> _policies = new(StringComparer.Ordinal);

		private IReadOnlyList<Entry> _entries = [];

		public SolutionSource(FakeWritableFileTree tree, FileOperationService service)
		{
			_tree = tree;
			_service = service;

			KeyComparer = new SolutionKeyComparer(s_projectOptions.PathComparison.Comparer);
			_service.FoldersChanged += HandleFoldersChanged;
		}

		public event EventHandler<ItemsChangedEventArgs<SolutionKey>>? ItemsChanged;

		public IEqualityComparer<SolutionKey> KeyComparer { get; }

		// The project that receives the items of the drop under way, which tells a move whose new path lies in several projects where it went.
		public string? DropProject { get; set; }

		public FileTreeSource GetProject(string projectId) => _projects[projectId];

		public FileTreePolicy GetPolicy(string projectId) => _policies[projectId];

		public void SetStructure(IReadOnlyList<Entry> entries)
		{
			List<Entry> wanted = [.. entries.SelectMany(Flatten)];

			foreach (string removed in _projects.Keys.Where(id => wanted.All(project => project.Name != id)).ToList())
			{
				_projects[removed].Dispose();

				_ = _projects.Remove(removed);
				_ = _policies.Remove(removed);
			}

			foreach (Entry project in wanted.Where(project => !_projects.ContainsKey(project.Name)))
				AddProject(project);

			_entries = entries;
			ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<SolutionKey>());
		}

		public SolutionKey GetKey(SolutionItem item) =>
			item.File is null ? new SolutionKey(ProjectId: null, item.Name) : new SolutionKey(item.ProjectId, item.File.FilePath);

		public IReadOnlyList<SolutionItem> GetRoots() => [.. _entries.Select(CreateItem)];

		public bool HasChildren(SolutionItem item) => item.File is null ? item.Members is { Count: > 0 } : GetProject(item).HasChildren(item.File);

		public bool TryGetChildren(SolutionItem item, out IReadOnlyList<SolutionItem> children)
		{
			if (item.File is null)
			{
				children = [.. (item.Members ?? []).Select(CreateItem)];
				return true;
			}

			bool known = GetProject(item).TryGetChildren(item.File, out IReadOnlyList<FileTreeItem> inner);

			children = [.. inner.Select(child => Wrap(item.ProjectId!, child))];
			return known;
		}

		public async ValueTask<IReadOnlyList<SolutionItem>> GetChildrenAsync(SolutionItem item, CancellationToken cancellationToken)
		{
			if (item.File is null)
				return TryGetChildren(item, out IReadOnlyList<SolutionItem> members) ? members : [];

			IReadOnlyList<FileTreeItem> inner = await GetProject(item).GetChildrenAsync(item.File, cancellationToken).ConfigureAwait(false);
			return [.. inner.Select(child => Wrap(item.ProjectId!, child))];
		}

		public IReadOnlyList<SolutionKey> GetAncestorKeys(SolutionKey key)
		{
			if (key.ProjectId is not { } projectId)
				return [];

			List<SolutionKey> ancestors = [];

			if (_entries.FirstOrDefault(entry => entry.Members?.Any(member => member.Name == projectId) == true) is { } group)
				ancestors.Add(group.Key);

			ancestors.AddRange(_projects[projectId].GetAncestorKeys(key.Path).Select(path => new SolutionKey(projectId, path)));
			return ancestors;
		}

		// Each project searches its own folder, and the matches carry the group and the project row above the folders of the project.
		public async ValueTask<IReadOnlyList<TreeListFilterMatch<SolutionKey>>> FindMatchesAsync(
			TreeListFilterQuery query,
			CancellationToken cancellationToken
		)
		{
			List<TreeListFilterMatch<SolutionKey>> matches = [];

			foreach ((string projectId, FileTreeSource project) in _projects.ToArray())
			{
				foreach (TreeListFilterMatch<string> match in await project.FindMatchesAsync(query, cancellationToken).ConfigureAwait(false))
				{
					SolutionKey key = new(projectId, match.Key);
					matches.Add(new TreeListFilterMatch<SolutionKey>(key, GetAncestorKeys(key)));
				}
			}

			return matches;
		}

		public void Dispose()
		{
			_service.FoldersChanged -= HandleFoldersChanged;

			foreach (FileTreeSource project in _projects.Values)
				project.Dispose();
		}

		private static IEnumerable<Entry> Flatten(Entry entry) => entry.RootFolder is null ? (entry.Members ?? []).SelectMany(Flatten) : [entry];

		private FileTreeSource GetProject(SolutionItem item) => _projects[item.ProjectId!];

		private SolutionItem CreateItem(Entry entry)
		{
			return entry.RootFolder is null
				? new SolutionItem(ProjectId: null, Name: entry.Name, File: null, Members: entry.Members)
				: new SolutionItem(entry.Name, entry.Name, _projects[entry.Name].RootItem);
		}

		private static SolutionItem Wrap(string projectId, FileTreeItem item) => new(projectId, item.Name, item);

		private void AddProject(Entry project)
		{
			FileTreeSource source = new(project.RootFolder!, _tree, s_projectOptions with { EntryFilter = project.EntryFilter });

			// A project source reports the reloads of its own folders; this source reports the moves, because a source that followed the service would report every move, wherever it went.
			source.ItemsChanged += (_, change) =>
			{
				if (change.Kind == TreeListChangeKind.Invalidated)
					ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<SolutionKey>(new SolutionKey(project.Name, change.Key)));
				else if (change.Kind == TreeListChangeKind.Reset)
					ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<SolutionKey>(new SolutionKey(project.Name, source.RootFolderPath)));
			};

			_projects[project.Name] = source;
			_policies[project.Name] = new FileTreePolicy(_service, source);
		}

		private void HandleFoldersChanged(object? sender, FoldersChangedEventArgs e)
		{
			foreach (FileOperationStep step in e.Steps)
			{
				if (step is { Kind: FileOperationKind.Move, SourcePath: { } source })
					RaiseMoved(source, step.FilePath);
			}

			foreach (FileTreeSource project in _projects.Values.ToArray())
				project.HandleFoldersChanged(e.FolderPaths, e.CreatedPaths, e.DeletedPaths);
		}

		// The keys below a moved item are paths, so they all change with it, and a key keeps its project when the project holds the new path.
		private void RaiseMoved(string oldPath, string newPath)
		{
			SolutionKey Map(SolutionKey key)
			{
				if (key.ProjectId is not { } projectId || !IsSelfOrBelow(key.Path, oldPath))
					return key;

				string moved = s_projectOptions.PathComparison.Comparer.Equals(key.Path, oldPath)
					? newPath
					: LocalPath.Normalize(
						Path.Combine(newPath, key.Path[oldPath.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
					);

				return new SolutionKey(FindProject(projectId, moved), moved);
			}

			foreach ((string projectId, FileTreeSource project) in _projects.ToArray())
			{
				if (!IsSelfOrBelow(oldPath, project.RootFolderPath))
					continue;

				SolutionKey oldKey = new(projectId, oldPath);
				ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<SolutionKey>(oldKey, Map(oldKey), Map));
			}
		}

		private string FindProject(string preferred, string path)
		{
			if (Holds(preferred, path))
				return preferred;

			if (DropProject is { } receiving && Holds(receiving, path))
				return receiving;

			return _projects.Keys.FirstOrDefault(id => Holds(id, path)) ?? preferred;
		}

		private bool Holds(string projectId, string path) =>
			_projects.TryGetValue(projectId, out FileTreeSource? project) && IsSelfOrBelow(path, project.RootFolderPath);

		private static bool IsSelfOrBelow(string path, string folder)
		{
			return s_projectOptions.PathComparison.Comparer.Equals(path, folder)
				|| LocalPath.IsDirectoryOrDescendant(path, folder, s_projectOptions.PathComparison);
		}
	}

	// Adapts the drag and the drop of the tree to the policy of the project that holds the row, so one move runs through the shared service.
	private sealed class SolutionPolicy(SolutionSource source) : IDragSourcePolicy, IDropPolicy
	{
		public string SourceKind => "solution";

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) =>
			items.OfType<SolutionItem>().Any(item => item.File is null || item.File.IsReadOnly) ? TransferEffects.None : MoveOrCopy;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) =>
			[.. items.OfType<SolutionItem>().Select(item => item.File?.FilePath).OfType<string>()];

		public void HandleDragCompleted(DragSession session, TransferResult result) { }

		public DropDecision Decide(DropRequest request)
		{
			return request.TargetItem is SolutionItem { ProjectId: { } projectId, File: { } folder }
				? source.GetPolicy(projectId).Decide(request with { TargetItem = folder })
				: DropDecision.Reject();
		}

		public async Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
		{
			if (request.TargetItem is not SolutionItem { ProjectId: { } projectId, File: { } folder })
				return TransferResult.Failed("The drop has no project.");

			source.DropProject = projectId;

			try
			{
				TransferResult result = await source
					.GetPolicy(projectId)
					.DropAsync(request with { TargetItem = folder }, decision, cancellationToken)
					.ConfigureAwait(false);

				return result.Outcome == TransferOutcome.Completed
					? TransferResult.Completed(
						result.Effect,
						[.. result.NewKeys.OfType<string>().Select(path => (object)new SolutionKey(projectId, path))]
					)
					: result;
			}
			finally
			{
				source.DropProject = null;
			}
		}
	}

	private sealed class SolutionHost : IDisposable
	{
		public SolutionHost()
		{
			Tree = new FakeWritableFileTree(TestPaths.Root, ignoreCase: true);
			Service = new FileOperationService(fileSystem: Tree, namePolicy: FileNamePolicy.Windows);
			Source = new SolutionSource(Tree, Service);
			Policy = new SolutionPolicy(Source);

			Controller = new TreeListController<SolutionItem, SolutionKey>(
				Source,
				hooks: new TreeListControllerHooks<SolutionItem> { DescribeItem = item => item.Describe() },
				dispatcher: new SynchronizationContextDispatcher(),
				reportFault: Faults.Add
			);

			Hub = new DragHub();

			Coordinator = new TreeListDragCoordinator<SolutionItem, SolutionKey>(
				Controller,
				Hub,
				sourcePolicy: Policy,
				dropPolicy: Policy,
				reportFault: Faults.Add
			);
		}

		public FakeWritableFileTree Tree { get; }

		public FileOperationService Service { get; }

		public SolutionSource Source { get; }

		public SolutionPolicy Policy { get; }

		public TreeListController<SolutionItem, SolutionKey> Controller { get; }

		public DragHub Hub { get; }

		public TreeListDragCoordinator<SolutionItem, SolutionKey> Coordinator { get; }

		public List<Exception> Faults { get; } = [];

		public Entry Project(string name, string relativeFolder, FileTreeEntryFilter? entryFilter = null) =>
			new(name, RootFolder: Tree.PathOf(relativeFolder), Members: null, entryFilter);

		public static Entry Group(string name, params Entry[] members) => new(name, RootFolder: null, members);

		public SolutionKey Key(string projectId, string relativePath) => new(projectId, Tree.PathOf(relativePath));

		public string[] Labels() => [.. Controller.GetRows(0, Controller.RowCount).Select(row => row.Descriptor.Label)];

		public Task WaitForRowsAsync(params string[] expected)
		{
			return TestPolling.UntilOnCallerContextAsync(
				() => Labels().SequenceEqual(expected),
				TestPolling.DefaultTimeout,
				$"Expected rows [{string.Join(", ", expected)}] but saw [{string.Join(", ", Labels())}]."
			);
		}

		// Presses a row, drags the selection and drops it on another row, the way a window does, and waits for the transfer.
		public async Task<TransferResult> DropSelectionAsync(int row, int target)
		{
			Controller.SelectRow(row, InputModifiers.None);
			Coordinator.HandlePress(row, InputModifiers.None);

			SystemDragRequest request = Coordinator.StartDrag()!;
			DragPayload payload = Hub.ReadPayload(request.DescriptorText, request.FilePaths, null);
			DropResult drop = Coordinator.HandleDrop(payload, hit: Over(target), modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

			Coordinator.HandleDragFinished(drop.Effect);
			return await drop.Completion;
		}

		public void Dispose()
		{
			Coordinator.Dispose();
			Controller.Dispose();
			Source.Dispose();
		}
	}
}
