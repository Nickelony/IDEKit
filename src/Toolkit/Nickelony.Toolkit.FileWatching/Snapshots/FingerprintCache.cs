namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Carries the held snapshot whose content fingerprints a walk may reuse for files that have not changed.
/// </summary>
/// <param name="HeldSnapshot">The snapshot the tracker held when the capture began, keyed by normalized path.</param>
/// <param name="CaptureStartUtc">
/// The time at which the capture that produced <paramref name="HeldSnapshot"/> began.
/// </param>
/// <remarks>
/// A held fingerprint is reused only for a file whose length and last write time are unchanged and whose write time
/// is older than the capture start by at least the safety margin. A newer write can share its timestamp with a later
/// write on a coarse file-system clock, so that file is fingerprinted again.
/// </remarks>
internal readonly record struct FingerprintCache(IReadOnlyDictionary<string, FileSnapshotEntry> HeldSnapshot, DateTimeOffset CaptureStartUtc)
{
	/// <summary>
	/// The minimum age of a last write time, measured against the capture start, for its fingerprint to be reusable.
	/// </summary>
	internal static TimeSpan SafetyMargin { get; } = TimeSpan.FromSeconds(2);

	/// <summary>Looks up the held fingerprint of a file whose current length and last write time are known.</summary>
	/// <param name="normalizedPath">The normalized file path.</param>
	/// <param name="lastWriteTimeUtcTicks">The file's current last write time in ticks.</param>
	/// <param name="length">The file's current length.</param>
	/// <param name="fingerprint">Receives the held fingerprint when it is reusable.</param>
	/// <returns>
	/// <see langword="true"/> when the held fingerprint describes the file; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetFingerprint(string normalizedPath, long lastWriteTimeUtcTicks, long length, out ulong fingerprint)
	{
		fingerprint = 0;

		if (!HeldSnapshot.TryGetValue(normalizedPath, out FileSnapshotEntry held))
			return false;

		if (held.IsDirectory || held.Length != length || held.LastWriteTimeUtcTicks != lastWriteTimeUtcTicks)
			return false;

		if (lastWriteTimeUtcTicks > CaptureStartUtc.UtcTicks - SafetyMargin.Ticks)
			return false;

		fingerprint = held.ContentFingerprint;
		return true;
	}
}
