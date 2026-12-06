using System.Diagnostics;
using System.Windows.Threading;
using Nickelony.Toolkit.Testing;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

/// <summary>
/// Types a filter text into an explorer of a few thousand files, all of them expanded, with badges on some rows, shown in a window: the setup of a host
/// whose explorer filter held the UI thread for most of a second.
/// </summary>
/// <remarks>
/// The tests measure each key from the call of <c>SetFilterText</c> to the dispatcher going idle, so the rebuild of the rows, the publish, the layout of the
/// view and the search of the source count together. A host that sees more time per key spends it outside the library, such as in its descriptor, its icons
/// or its decoration source.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class FileTreeFilterTypingTests
{
	public TestContext TestContext { get; set; } = null!;

	private const int FolderCount = 100;
	private const int FilesPerFolder = 50;
	private const int RowCount = FolderCount * (FilesPerFolder + 1);

	private static readonly string[] s_keys = ["f", "fi", "fil", "file", "file0", "file00", "file001", "file001_", "file001_0"];

	private sealed class Badges : ITreeListDecorationSource<string>
	{
		public Dictionary<string, TreeListDecoration> Map { get; } = new(StringComparer.OrdinalIgnoreCase);

		public event EventHandler? DecorationsChanged;

		public TreeListDecoration? GetDecoration(string key) => Map.GetValueOrDefault(key);

		public IReadOnlyList<string> GetPropagatingKeys() => [.. Map.Keys];

		public void Raise() => DecorationsChanged?.Invoke(this, EventArgs.Empty);
	}

	private sealed class ExplorerTestHost : IDisposable
	{
		private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);
		private readonly FileTreeSource _source;
		private readonly HostWindow _window;

		public ExplorerTestHost(TreeListFilterMode mode)
		{
			SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

			for (int folder = 0; folder < FolderCount; folder++)
			{
				_ = _tree.AddFolder($"dir{folder:D3}");

				for (int file = 0; file < FilesPerFolder; file++)
					_ = _tree.AddFile($"dir{folder:D3}/file{folder:D3}_{file:D2}.cs");
			}

			for (int folder = 0; folder < FolderCount; folder += 7)
			{
				for (int file = 0; file < FilesPerFolder; file += 5)
				{
					Badges.Map[_tree.PathOf($"dir{folder:D3}/file{folder:D3}_{file:D2}.cs")] =
						new TreeListDecoration { Kind = TreeListDecorationKind.Dimmed, Badge = "M", PropagateKindToAncestors = true };
				}
			}

			_source = new FileTreeSource(_tree.Root, _tree, FileTreeSourceOptions.Default with { CompactFolders = false });

			Controller = new TreeListController<FileTreeItem, string>(
				_source,
				new TreeListControllerHooks<FileTreeItem> { DescribeItem = item => item.Describe() },
				decorations: Badges,
				reportFault: Faults.Add
			);

			Controller.SetFilterMode(mode);

			_window = new HostWindow
			{
				Content = new TreeListView(Controller),
				Width = 800.0,
				Height = 600.0,
				ShowActivated = false,
				ShowInTaskbar = false,
			};

			_window.Show();

			Pump(() => Controller.RowCount == FolderCount);

			for (int folder = 0; folder < FolderCount; folder++)
				_ = Controller.ExpandAsync(_tree.PathOf($"dir{folder:D3}"));

			Pump(() => Controller.RowCount == RowCount);
			Idle();
		}

		public Badges Badges { get; } = new();

		public List<Exception> Faults { get; } = [];

		public TreeListController<FileTreeItem, string> Controller { get; }

		public static void Idle() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, static () => { });

		public static void Pump(Func<bool> done)
		{
			var clock = Stopwatch.StartNew();

			while (!done() && clock.Elapsed < TimeSpan.FromSeconds(20.0))
				Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, static () => { });

			Assert.IsTrue(done(), "The explorer did not settle.");
		}

		public void Dispose()
		{
			_window.Close();
			Controller.Dispose();
			_source.Dispose();
		}
	}

	[TestMethod]
	[DataRow(TreeListFilterMode.Substring)]
	[DataRow(TreeListFilterMode.Fuzzy)]
	public void EachKeyOfAFilterOverAnExplorer_TellsTheViewOnce_AndTheRowsShrinkAsTheTextGrows(TreeListFilterMode mode)
	{
		using var host = new ExplorerTestHost(mode);

		int published = 0;
		int previousRows = RowCount;

		host.Controller.StateChanged += (_, _) => published++;

		foreach (string key in s_keys)
		{
			published = 0;

			host.Controller.SetFilterText(key);
			Pump(host, TimeSpan.FromMilliseconds(300.0));

			Assert.AreEqual(1, published, $"The reads of the rows for '{key}'.");
			Assert.IsLessThanOrEqualTo(previousRows, host.Controller.RowCount, $"The rows for '{key}'.");

			previousRows = host.Controller.RowCount;
		}

		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	[DataRow(TreeListFilterMode.Substring)]
	[DataRow(TreeListFilterMode.Fuzzy)]
	public void EachKeyOfAFilterOverAnExplorer_FitsTheBudgetOfAFewFrames(TreeListFilterMode mode)
	{
		using var host = new ExplorerTestHost(mode);

		// The first key pays for the first run of the code, which a host sees once.
		host.Controller.SetFilterText("f");
		ExplorerTestHost.Idle();

		foreach (string key in s_keys.Skip(1))
		{
			TimeSpan best = TestMeasurements.BestOf(
				() =>
				{
					host.Controller.SetFilterText(string.Empty);
					ExplorerTestHost.Idle();
					host.Controller.SetFilterText(key);
					ExplorerTestHost.Idle();
				},

				sampleCount: 3
			);

			TestContext.WriteLine($"{mode} key '{key}': {best.TotalMilliseconds:F1} ms");

			Assert.IsLessThan(TimeSpan.FromMilliseconds(250.0), best, $"The key '{key}' took {best.TotalMilliseconds:F0} ms.");
		}
	}

	[TestMethod]
	public void ABurstOfBadgeChanges_TellsTheViewOnce()
	{
		using var host = new ExplorerTestHost(TreeListFilterMode.Substring);

		int published = 0;

		host.Controller.StateChanged += (_, _) => published++;

		for (int index = 0; index < 20; index++)
			host.Badges.Raise();

		ExplorerTestHost.Idle();

		Assert.AreEqual(1, published);
	}

	private static void Pump(ExplorerTestHost host, TimeSpan duration)
	{
		var clock = Stopwatch.StartNew();

		while (clock.Elapsed < duration)
			Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, static () => { });

		ExplorerTestHost.Idle();
	}
}
