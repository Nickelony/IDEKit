namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Decides for each file and folder whether a file tree or a file
/// list shows it, dims it or hides it, and tells them when its answers change.
/// </summary>
/// <remarks>
/// <para>
/// The filter sits beside the globs of <see cref="PathGlobFilter"/> and the rules of <see cref="GitIgnoreFilter"/>,
/// which are fixed when a walk or a source is made: an entry that either excludes
/// is gone before the filter sees it. A host that shares one filter between a tree and a file list gets
/// the same entries in both, and a call of <see cref="Invalidate"/> makes both read again.
/// </para>
/// <para>
/// The rule runs on any thread, and several calls can overlap, so a rule that reads state of the host reads it safely.
/// The rule must never throw, because an exception from it propagates to the consumer of the walk. Hidden and dimmed
/// entries prune a walk, so a folder that is hidden or dimmed is never entered, and an entry below a dimmed folder
/// is dimmed whatever the rule says.
/// </para>
/// </remarks>
public sealed class FileTreeEntryFilter
{
	private readonly Func<FileTreeEntry, string, FileTreeEntryVisibility> _decide;

	/// <summary>Creates a filter that judges each entry with <paramref name="decide"/>.</summary>
	/// <param name="decide">
	/// Decides from an entry and its path below the root folder that holds it, written with slashes
	/// as <see cref="PathGlobFilter"/> writes it.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="decide"/> is <see langword="null"/>.</exception>
	public FileTreeEntryFilter(Func<FileTreeEntry, string, FileTreeEntryVisibility> decide)
	{
		ArgumentNullException.ThrowIfNull(decide);
		_decide = decide;
	}

	/// <summary>
	/// Raised when <see cref="Invalidate"/> is called, on the thread that called it, so a tree or a file list that uses
	/// the filter reads again.
	/// </summary>
	/// <remarks>
	/// A handler returns quickly and starts any read on another thread.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>Judges one entry.</summary>
	/// <param name="entry">The entry, with its full path, its name, whether it is a folder and its attributes.</param>
	/// <param name="relativePath">
	/// The path of the entry below the root folder that holds it, written with slashes.
	/// </param>
	/// <returns>How the entry shows.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="relativePath"/> is <see langword="null"/>.</exception>
	public FileTreeEntryVisibility GetVisibility(FileTreeEntry entry, string relativePath)
	{
		ArgumentNullException.ThrowIfNull(relativePath);
		return _decide(entry, relativePath);
	}

	/// <summary>Tells every tree and file list that uses the filter that its answers changed.</summary>
	/// <remarks>
	/// A host whose rule reads state of its own sets that state and calls this once.
	/// </remarks>
	public void Invalidate() => Changed?.Invoke(this, EventArgs.Empty);
}
