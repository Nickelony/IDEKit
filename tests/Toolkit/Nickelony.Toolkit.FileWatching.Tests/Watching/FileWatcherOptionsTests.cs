namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileWatcherOptionsTests
{
	private static readonly FileWatchSpecification[] s_specifications = [new("*.cs", IncludeSubdirectories: true)];

	[TestMethod]
	public void Default_DebouncesQuicklyAndBuffersTheMostTheSystemAllows()
	{
		FileWatcherOptions options = FileWatcherOptions.Default;

		Assert.AreEqual(TimeSpan.FromMilliseconds(250), options.DispatchDebounceDelay);
		Assert.AreEqual(TimeSpan.FromSeconds(2), options.MaxDispatchDelay);
		Assert.AreEqual(3, options.MaxDispatchAttempts);
		Assert.AreEqual(TimeSpan.Zero, options.MaxLockedFileWait);
		Assert.AreEqual(64 * 1024, options.BufferSize);
	}

	[TestMethod]
	public void TheDelays_RejectAZeroOrNegativeValue()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileWatcherOptions { DispatchDebounceDelay = TimeSpan.Zero });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileWatcherOptions { MaxDispatchDelay = TimeSpan.FromSeconds(-1) });
	}

	[TestMethod]
	public void MaxDispatchAttempts_RejectsALimitBelowOne()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileWatcherOptions { MaxDispatchAttempts = 0 });
		Assert.AreEqual(1, new FileWatcherOptions { MaxDispatchAttempts = 1 }.MaxDispatchAttempts);
	}

	[TestMethod]
	public void MaxLockedFileWait_RejectsANegativeValueAndAcceptsZero()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileWatcherOptions { MaxLockedFileWait = TimeSpan.FromMilliseconds(-1) });
		Assert.AreEqual(TimeSpan.Zero, new FileWatcherOptions { MaxLockedFileWait = TimeSpan.Zero }.MaxLockedFileWait);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow((4 * 1024) - 1)]
	[DataRow((64 * 1024) + (4 * 1024))]
	public void BufferSize_RejectsASizeOutsideTheRangeTheSystemAccepts(int size) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileWatcherOptions { BufferSize = size });

	[TestMethod]
	public void BufferSize_RejectsASizeThatIsNoMultipleOfFourKibibytes() =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileWatcherOptions { BufferSize = (4 * 1024) + 1 });

	[TestMethod]
	public void Constructor_WithoutOptions_UsesTheDefaults()
	{
		using var watcher = new FileWatcher(
			rootFolderPath: Path.GetTempPath(),
			dispatchAsync: static (_, _) => Task.CompletedTask,
			watchSpecifications: s_specifications,
			options: null
		);

		Assert.IsFalse(watcher.IsDisposed);
	}

	[TestMethod]
	public void Constructor_AcceptsOptionsThatChangeEveryChoice()
	{
		var options = new FileWatcherOptions
		{
			DispatchDebounceDelay = TimeSpan.FromMilliseconds(10),
			MaxDispatchDelay = TimeSpan.FromMilliseconds(50),
			MaxDispatchAttempts = 5,
			MaxLockedFileWait = TimeSpan.FromSeconds(1),
			BufferSize = 8 * 1024,
		};

		using var watcher = new FileWatcher(
			rootFolderPath: Path.GetTempPath(),
			dispatchAsync: static (_, _) => Task.CompletedTask,
			watchSpecifications: s_specifications,
			options: options
		);

		Assert.IsFalse(watcher.IsDisposed);
	}

	[TestMethod]
	public void Constructor_TakesTheFailureHookBeforeTheOptionsBag_AndTheLoggerLast()
	{
		string?[] names = [.. typeof(FileWatcher).GetConstructors().Single().GetParameters().Select(static parameter => parameter.Name)];

		Assert.AreSequenceEqual(
			["rootFolderPath", "dispatchAsync", "watchSpecifications", "onWatcherFailed", "options", "pathComparison", "logger"],
			names
		);
	}

	[TestMethod]
	public void ReportRenames_IsOffByDefaultAndCanBeTurnedOn()
	{
		Assert.IsFalse(FileWatcherOptions.Default.ReportRenames);
		Assert.IsTrue(new FileWatcherOptions { ReportRenames = true }.ReportRenames);
	}
}
