namespace Nickelony.Toolkit.FileWatching;

/// <summary>Creates the snapshot tracker for one root folder.</summary>
/// <param name="rootFolderPath">The normalized root folder whose files are captured.</param>
/// <param name="watchSpecifications">The file patterns that participate in the tracked snapshot.</param>
/// <remarks>
/// This is the injection seam for the tracked-snapshot engine. A supervisor invokes the factory once per root folder, lazily when the tracker
/// is first used (usually the initial capture after watching starts).
/// </remarks>
public delegate IFileSnapshotTracker FileSnapshotTrackerFactory(
	string rootFolderPath,
	IReadOnlyList<FileWatchSpecification> watchSpecifications
);
