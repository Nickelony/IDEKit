namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Describes one replacement of a folder by a staged folder.</summary>
public sealed record AtomicFolderReplaceRequest
{
	/// <summary>
	/// The folder that holds the new content, complete, on the same volume as <see cref="DestinationFolderPath"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="AtomicFolderReplacer.CreateStagingFolderPath"/> names a sibling of the destination,
	/// which is on its volume.
	/// </remarks>
	public required string StagedFolderPath { get; init; }

	/// <summary>
	/// The folder to replace; when it does not exist, the staged folder is moved to it and nothing is set aside.
	/// </summary>
	public required string DestinationFolderPath { get; init; }

	/// <summary>
	/// Where the old folder waits while the swap runs, or <see langword="null"/> for a hidden sibling
	/// of the destination; it is on the volume of the destination.
	/// </summary>
	public string? BackupFolderPath { get; init; }

	/// <summary>
	/// Whether the old folder stays at <see cref="BackupFolderPath"/> once the swap succeeded,
	/// instead of being deleted; defaults to <see langword="false"/>.
	/// </summary>
	public bool KeepBackup { get; init; }
}

/// <summary>How the replacement of a folder ended.</summary>
/// <remarks>
/// The enum can grow as the replacer learns another end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum AtomicFolderReplaceOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The destination holds the complete new content.</summary>
	Replaced = 1,

	/// <summary>
	/// The swap did not begin or did not take effect, so the destination holds the content it held before.
	/// </summary>
	/// <remarks>
	/// The staged folder is where it was. This is the answer when the staged folder is missing and when the old folder
	/// could not be moved aside, such as for a process that works in it.
	/// </remarks>
	Failed = 2,

	/// <summary>The token canceled the replacement before the old folder was moved, so nothing changed.</summary>
	Canceled = 3,

	/// <summary>
	/// The old folder was moved aside, and put back after the staged folder could not be moved in, so the destination
	/// holds the content it held before.
	/// </summary>
	/// <remarks>
	/// The staged folder is where it was.
	/// </remarks>
	RolledBack = 4,

	/// <summary>The old folder was moved aside and could not be put back, so the destination does not exist.</summary>
	/// <remarks>
	/// The staged folder could not be moved in, and <see cref="AtomicFolderReplaceResult.BackupFolderPath"/> holds
	/// the old content.
	/// </remarks>
	RollbackFailed = 5,
}

/// <summary>The outcome of a replacement of a folder.</summary>
/// <param name="Outcome">How the replacement ended.</param>
/// <param name="Exception">
/// The error that ended a failed or rolled back replacement, or the error of a backup
/// that could not be deleted; otherwise, <see langword="null"/>.
/// </param>
/// <param name="BackupFolderPath">
/// The folder that still holds the old content: after <see cref="AtomicFolderReplaceOutcome.RollbackFailed"/>,
/// after a backup that was kept or could not be deleted; otherwise, <see langword="null"/>.
/// </param>
public sealed record AtomicFolderReplaceResult(AtomicFolderReplaceOutcome Outcome, Exception? Exception = null, string? BackupFolderPath = null);
