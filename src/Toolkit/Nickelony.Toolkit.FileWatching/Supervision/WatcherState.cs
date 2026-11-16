namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// The condition of one supervisor that its start, recovery and reconciliation steps share,
/// guarded by <see cref="SyncRoot"/>.
/// </summary>
/// <remarks>
/// Every member but <see cref="SyncRoot"/> and the failure-report flag is read and written under the lock.
/// The watcher factory, a watcher start, a snapshot capture and every dispatch run outside it, because a start
/// that fails disposes the native watchers it already started and waits for the notification lock of the watcher,
/// which a failure callback that waits for this lock can hold.
/// </remarks>
internal sealed class WatcherState
{
	private string? _reportedFailureCode;

	internal object SyncRoot { get; } = new();

	/// <summary>
	/// The active watcher, or <see langword="null"/> before the first start and while a recovery replaces it.
	/// </summary>
	internal IFileWatcher? Watcher { get; set; }

	/// <summary>The watcher start in progress, or <see langword="null"/> when none is.</summary>
	/// <remarks>
	/// The start frame observes the start outcome itself, so a failure callback raised while the start runs is absorbed
	/// instead of re-entering recovery, which would start a second watcher the start frame cannot track.
	/// </remarks>
	internal PendingWatcherStart? PendingStart { get; set; }

	/// <summary>Whether the supervisor was disposed.</summary>
	internal bool IsClosed { get; set; }

	/// <summary>
	/// The baseline capture of the latest start that asked for one, or <see langword="null"/> before the first start.
	/// </summary>
	internal BaselineGate? Baseline { get; set; }

	/// <summary>The number of reconciliations that began, which numbers each one.</summary>
	internal long ReconciliationGeneration { get; set; }

	/// <summary>
	/// The generation of the reconciliation that dispatches the delta: the latest one that began and did not abandon
	/// its capture.
	/// </summary>
	/// <remarks>
	/// An earlier one that finishes later dispatches nothing.
	/// </remarks>
	internal long DeltaOwnerGeneration { get; set; }

	/// <summary>
	/// The generations of the reconciliations that compare against <see cref="UnreconciledSnapshot"/>
	/// and have not ended their capture, so the delta passes to the newest of them when the owner abandons its capture.
	/// </summary>
	internal SortedSet<long> ComparingReconciliations { get; } = [];

	/// <summary>
	/// The tracked snapshot as the owner last saw it, or <see langword="null"/> when the tracked snapshot
	/// is what the owner saw.
	/// </summary>
	/// <remarks>
	/// It holds the state from the first reconciliation whose capture replaced the tracked snapshot until a dispatch
	/// of the delta succeeds.
	/// </remarks>
	internal IReadOnlyDictionary<string, FileSnapshotEntry>? UnreconciledSnapshot { get; set; }

	/// <summary>
	/// Claims the report of a failure, which is raised once per code until <see cref="RearmFailureReport"/>.
	/// </summary>
	/// <param name="code">The <see cref="FileWatchFailureCodes"/> value of the failure.</param>
	/// <returns>
	/// <see langword="true"/> when the caller claimed the report; <see langword="false"/> when this code
	/// was raised already.
	/// </returns>
	internal bool TryClaimFailureReport(string code) =>
		!string.Equals(Interlocked.Exchange(ref _reportedFailureCode, code), code, StringComparison.Ordinal);

	internal void RearmFailureReport() => Interlocked.Exchange(ref _reportedFailureCode, null);
}
