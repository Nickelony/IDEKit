using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Converts the kind of a watched file change to the kind that the protocol names.</summary>
/// <remarks>
/// The protocol has no rename in <c>workspace/didChangeWatchedFiles</c>, so <see cref="SplitRenames"/> turns
/// a <see cref="FileChangeKind.Renamed"/> change into a deletion and a creation before the conversion.
/// </remarks>
internal static class ProtocolFileChangeConversion
{
	/// <summary>
	/// Replaces each renamed change with the deletion of its old path and the creation of its new path,
	/// and keeps every other change as it is.
	/// </summary>
	/// <param name="changes">The changes of a batch, in dispatch order.</param>
	/// <returns>
	/// The changes in the same order, without a renamed change. A renamed change that names no old path becomes
	/// a creation of its path.
	/// </returns>
	/// <remarks>
	/// A watcher reports renames only when its <c>FileWatcherOptions.ReportRenames</c> is on, which a host can set
	/// through the provider options or through a watcher of its own, so the provider splits them here for the server
	/// whatever the option says.
	/// </remarks>
	internal static IEnumerable<FileChange> SplitRenames(IReadOnlyList<FileChange> changes)
	{
		foreach (FileChange change in changes)
		{
			if (change.Kind != FileChangeKind.Renamed)
			{
				yield return change;
				continue;
			}

			if (change.OldFilePath is not null)
				yield return new FileChange(change.OldFilePath, FileChangeKind.Deleted);

			yield return new FileChange(change.FilePath, FileChangeKind.Created);
		}
	}

	/// <summary>Converts a file change kind to its protocol counterpart.</summary>
	/// <param name="kind">The change kind of the watching engine.</param>
	/// <returns>The protocol kind with the same meaning.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="kind"/> is not a defined value or is <see cref="FileChangeKind.Renamed"/>,
	/// which <see cref="SplitRenames"/> removes before a change gets here.
	/// </exception>
	internal static FileChangeType ToProtocol(FileChangeKind kind)
	{
		return kind switch
		{
			FileChangeKind.Created => FileChangeType.Created,
			FileChangeKind.Changed => FileChangeType.Changed,
			FileChangeKind.Deleted => FileChangeType.Deleted,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The change kind is not a defined value."),
		};
	}
}
