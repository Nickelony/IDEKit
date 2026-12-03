using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how the debouncer holds the refresh of a changed document and drops it, with a fake clock so no test waits.
/// </summary>
[TestClass]
public sealed class DocumentRefreshDebouncerTests
{
	private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(100);

	[TestMethod]
	public void Refresh_AChange_StartsNothingBeforeTheDelay_AndOneRefreshAfterIt()
	{
		using var host = new DebouncerHost();
		MirroredDocumentSnapshot document = host.Synchronize("a.lua", "one");

		host.Debouncer.Refresh(document, DocumentSynchronizationKind.Change);

		Assert.IsEmpty(host.Started);
		Assert.AreEqual(1, host.Debouncer.HeldCount);

		host.Time.Advance(s_delay - TimeSpan.FromMilliseconds(1));
		Assert.IsEmpty(host.Started);

		host.Time.Advance(TimeSpan.FromMilliseconds(1));

		Assert.AreSame(document, Assert.ContainsSingle(host.Started));
		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public void Refresh_ABurstOfChanges_StartsOneRefreshWithTheLastSnapshot_OnceTheBurstIsQuiet()
	{
		using var host = new DebouncerHost();
		var snapshots = new List<MirroredDocumentSnapshot>();

		foreach (string content in new[] { "one", "two", "three", "four" })
		{
			MirroredDocumentSnapshot snapshot = host.Synchronize("a.lua", content);
			snapshots.Add(snapshot);
			host.Debouncer.Refresh(snapshot, DocumentSynchronizationKind.Change);

			// Each gap is shorter than the delay, so the first timer fires inside the burst and must wait out the rest of the delay.
			host.Time.Advance(s_delay - TimeSpan.FromMilliseconds(20));
		}

		Assert.IsEmpty(host.Started);

		host.Time.Advance(TimeSpan.FromMilliseconds(20));

		Assert.AreSame(snapshots[^1], Assert.ContainsSingle(host.Started));
		Assert.AreEqual(0, host.Debouncer.HeldCount);
	}

	[TestMethod]
	public void Refresh_AChangeInsideTheDelay_MovesTheDeadlineByTheDelayFromTheLastChange()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);
		host.Time.Advance(TimeSpan.FromMilliseconds(90));

		MirroredDocumentSnapshot second = host.Synchronize("a.lua", "two");
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		// The first deadline passes without a refresh, because the second change moved it to 190 ms.
		host.Time.Advance(TimeSpan.FromMilliseconds(90));
		Assert.IsEmpty(host.Started);

		host.Time.Advance(TimeSpan.FromMilliseconds(10));
		Assert.AreSame(second, Assert.ContainsSingle(host.Started));
	}

	[TestMethod]
	public void Refresh_AChangeAfterTheRefreshStarted_HoldsANewRefresh()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);
		host.Time.Advance(s_delay);

		MirroredDocumentSnapshot second = host.Synchronize("a.lua", "two");
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		Assert.HasCount(1, host.Started);

		host.Time.Advance(s_delay);

		Assert.HasCount(2, host.Started);
		Assert.AreSame(second, host.Started[1]);
	}

	[TestMethod]
	public void Refresh_AnOpen_StartsAtOnceAndArmsNoTimer()
	{
		using var host = new DebouncerHost();
		MirroredDocumentSnapshot document = host.Synchronize("a.lua", "one");

		host.Debouncer.Refresh(document, DocumentSynchronizationKind.Open);

		Assert.AreSame(document, Assert.ContainsSingle(host.Started));
		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public void Refresh_AnOpenAfterAChange_StartsAtOnceAndDropsTheHeldRefresh()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);

		MirroredDocumentSnapshot reopened = host.Synchronize("a.lua", "two");
		host.Debouncer.Refresh(reopened, DocumentSynchronizationKind.Open);

		Assert.AreSame(reopened, Assert.ContainsSingle(host.Started));
		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 2);

		Assert.HasCount(1, host.Started);
	}

	[TestMethod]
	public void Refresh_AnOpenWhoseSnapshotIsOlderThanTheHeldOne_KeepsTheHeldRefresh()
	{
		using var host = new DebouncerHost();

		MirroredDocumentSnapshot older = host.Synchronize("a.lua", "one");
		MirroredDocumentSnapshot newer = host.Synchronize("a.lua", "two");

		Assert.IsTrue(older.Version < newer.Version);

		host.Debouncer.Refresh(newer, DocumentSynchronizationKind.Change);
		host.Debouncer.Refresh(older, DocumentSynchronizationKind.Open);

		Assert.AreSame(older, Assert.ContainsSingle(host.Started));
		Assert.AreEqual(1, host.Debouncer.HeldCount);

		host.Time.Advance(s_delay);

		Assert.HasCount(2, host.Started);
		Assert.AreSame(newer, host.Started[1]);
	}

	[TestMethod]
	public void Refresh_WithTheDelayOff_StartsEveryChangeAtOnce()
	{
		using var host = new DebouncerHost(delay: TimeSpan.Zero);

		MirroredDocumentSnapshot first = host.Synchronize("a.lua", "one");
		MirroredDocumentSnapshot second = host.Synchronize("a.lua", "two");

		host.Debouncer.Refresh(first, DocumentSynchronizationKind.Change);
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		Assert.HasCount(2, host.Started);
		Assert.AreSame(first, host.Started[0]);
		Assert.AreSame(second, host.Started[1]);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public void Refresh_ChangesOfTwoDocuments_AreHeldAndStartedSeparately()
	{
		using var host = new DebouncerHost();

		MirroredDocumentSnapshot first = host.Synchronize("a.lua", "one");
		host.Debouncer.Refresh(first, DocumentSynchronizationKind.Change);

		host.Time.Advance(TimeSpan.FromMilliseconds(60));

		MirroredDocumentSnapshot second = host.Synchronize("b.lua", "one");
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		Assert.AreEqual(2, host.Debouncer.HeldCount);

		host.Time.Advance(TimeSpan.FromMilliseconds(40));
		Assert.AreSame(first, Assert.ContainsSingle(host.Started));

		host.Time.Advance(TimeSpan.FromMilliseconds(60));

		Assert.HasCount(2, host.Started);
		Assert.AreSame(second, host.Started[1]);
	}

	[TestMethod]
	public void Refresh_PathsThatTheComparisonCallsEqual_ShareOneHeldRefresh()
	{
		using var host = new DebouncerHost(pathComparison: LocalPathComparisonPolicy.CaseInsensitive);

		host.Debouncer.Refresh(host.Synchronize("A.lua", "one"), DocumentSynchronizationKind.Change);

		MirroredDocumentSnapshot second = host.Synchronize("a.lua", "two");
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		Assert.AreEqual(1, host.Debouncer.HeldCount);

		host.Time.Advance(s_delay);

		Assert.AreSame(second, Assert.ContainsSingle(host.Started));
	}

	[TestMethod]
	public void Cancel_DropsTheHeldRefreshAndItsTimer()
	{
		using var host = new DebouncerHost();
		MirroredDocumentSnapshot document = host.Synchronize("a.lua", "one");

		host.Debouncer.Refresh(document, DocumentSynchronizationKind.Change);
		host.Debouncer.Cancel(document.DocumentUri);

		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 2);

		Assert.IsEmpty(host.Started);
	}

	[TestMethod]
	public void Cancel_OneDocument_KeepsTheHeldRefreshOfAnother()
	{
		using var host = new DebouncerHost();

		MirroredDocumentSnapshot canceled = host.Synchronize("a.lua", "one");
		MirroredDocumentSnapshot kept = host.Synchronize("b.lua", "one");

		host.Debouncer.Refresh(canceled, DocumentSynchronizationKind.Change);
		host.Debouncer.Refresh(kept, DocumentSynchronizationKind.Change);

		host.Debouncer.Cancel(canceled.DocumentUri);

		host.Time.Advance(s_delay);

		Assert.AreSame(kept, Assert.ContainsSingle(host.Started));
	}

	[TestMethod]
	public void Cancel_ThenAChange_HoldsANewRefresh()
	{
		using var host = new DebouncerHost();

		MirroredDocumentSnapshot first = host.Synchronize("a.lua", "one");
		host.Debouncer.Refresh(first, DocumentSynchronizationKind.Change);
		host.Debouncer.Cancel(first.DocumentUri);

		MirroredDocumentSnapshot second = host.Synchronize("a.lua", "two");
		host.Debouncer.Refresh(second, DocumentSynchronizationKind.Change);

		host.Time.Advance(s_delay);

		Assert.AreSame(second, Assert.ContainsSingle(host.Started));
	}

	[TestMethod]
	public void Dispose_WithHeldRefreshes_LeavesNoTimerAndStartsNothing()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);
		host.Debouncer.Refresh(host.Synchronize("b.lua", "one"), DocumentSynchronizationKind.Change);

		Assert.AreEqual(2, host.Time.ArmedTimerCount);

		host.Debouncer.Dispose();

		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 2);

		Assert.IsEmpty(host.Started);
	}

	[TestMethod]
	public void Refresh_AfterDispose_HoldsAndStartsNothing()
	{
		using var host = new DebouncerHost();
		host.Debouncer.Dispose();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);
		host.Debouncer.Refresh(host.Synchronize("b.lua", "one"), DocumentSynchronizationKind.Open);

		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
		Assert.IsEmpty(host.Started);
	}

	[TestMethod]
	public void Dispose_Twice_IsAccepted()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Dispose();
		host.Debouncer.Dispose();

		Assert.AreEqual(0, host.Debouncer.HeldCount);
	}

	[TestMethod]
	public void TheTimer_ForADocumentThatIsNoLongerTracked_StartsNothing()
	{
		using var host = new DebouncerHost();
		MirroredDocumentSnapshot document = host.Synchronize("a.lua", "one");

		host.Debouncer.Refresh(document, DocumentSynchronizationKind.Change);
		host.Documents.Close(document.DocumentUri);

		host.Time.Advance(s_delay);

		Assert.IsEmpty(host.Started);
		Assert.AreEqual(0, host.Debouncer.HeldCount);
	}

	[TestMethod]
	public void TheTimer_WhenTheProviderIsDisposed_StartsNothing()
	{
		using var host = new DebouncerHost();

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);
		host.Disposal.Signal();

		host.Time.Advance(s_delay);

		Assert.IsEmpty(host.Started);
	}

	[TestMethod]
	public void TheTimer_WhenTheStartThrows_ContainsAndLogsTheFault()
	{
		using var logger = new RecordingLogger();

		using var host = new DebouncerHost(logger: logger, onStart: static _ => throw new InvalidOperationException("The refresh could not start."));

		host.Debouncer.Refresh(host.Synchronize("a.lua", "one"), DocumentSynchronizationKind.Change);

		host.Time.Advance(s_delay);

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning));
		Assert.AreEqual(0, host.Debouncer.HeldCount);
	}

	[TestMethod]
	public async Task Refresh_WithTheSystemClock_StartsOneRefreshAfterTheBurst()
	{
		// The calls follow each other without a wait: a wait between them stretches past a short delay on a busy machine, and then the burst
		// legitimately ends and starts a refresh of its own. The delay is long enough that a thread must stall for most of it to split the burst.
		using var host = new DebouncerHost(delay: TimeSpan.FromMilliseconds(400), timeProvider: TimeProvider.System);

		var snapshots = new List<MirroredDocumentSnapshot>();

		for (int i = 0; i < 3; i++)
		{
			MirroredDocumentSnapshot snapshot = host.Synchronize("a.lua", "content " + i);
			snapshots.Add(snapshot);
			host.Debouncer.Refresh(snapshot, DocumentSynchronizationKind.Change);
		}

		Assert.IsTrue(await TestPolling.ForConditionAsync(() => host.Started.Count == 1, TestPolling.DefaultTimeout).ConfigureAwait(false));
		Assert.AreSame(snapshots[^1], host.Started[0]);

		// The refresh left the held set before it started, so no timer remains that could start a second one.
		Assert.AreEqual(0, host.Debouncer.HeldCount);
		Assert.HasCount(1, host.Started);
	}

	private sealed class DebouncerHost : IDisposable
	{
		private readonly object _syncRoot = new();
		private readonly List<MirroredDocumentSnapshot> _started = [];

		internal DebouncerHost(
			TimeSpan? delay = null,
			LocalPathComparisonPolicy? pathComparison = null,
			ILogger? logger = null,
			Action<MirroredDocumentSnapshot>? onStart = null,
			TimeProvider? timeProvider = null
		)
		{
			LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default with
			{
				RefreshDebounceDelay = delay ?? s_delay,

				IdentityPolicy = pathComparison is { } comparison
					? new DocumentIdentityPolicy { DefaultPathComparison = comparison }
					: LanguageServerFeatureProviderOptions.Default.IdentityPolicy,
			};

			Documents = new MirroredDocumentTracker(options.IdentityPolicy);
			Time = new FakeTimeProvider();

			var context = new ProviderContext(
				client: null,
				Documents,
				Disposal,
				providerDisplayName: "Test",
				options,
				logger: logger ?? NullLogger.Instance,
				timeProvider: timeProvider ?? Time
			);

			Debouncer = new DocumentRefreshDebouncer(
				context,

				document =>
				{
					lock (_syncRoot)
						_started.Add(document);

					onStart?.Invoke(document);
				}
			);
		}

		internal ProviderLifetime Disposal { get; } = new();

		internal MirroredDocumentTracker Documents { get; }

		internal FakeTimeProvider Time { get; }

		internal DocumentRefreshDebouncer Debouncer { get; }

		internal IReadOnlyList<MirroredDocumentSnapshot> Started
		{
			get
			{
				lock (_syncRoot)
					return [.. _started];
			}
		}

		/// <summary>
		/// Opens or changes a tracked document and returns the snapshot the tracker holds afterwards.
		/// </summary>
		internal MirroredDocumentSnapshot Synchronize(string fileName, string content)
		{
			string filePath = TestPaths.Script(fileName);

			Documents.Synchronize(filePath, content, leases: DocumentLeaseKinds.Open);

			return Documents.GetDocumentSnapshot(filePath) ?? throw new InvalidOperationException("The synchronized document should be tracked.");
		}

		public void Dispose() => Debouncer.Dispose();
	}
}
