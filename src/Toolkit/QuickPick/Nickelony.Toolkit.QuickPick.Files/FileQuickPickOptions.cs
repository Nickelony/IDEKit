using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// Carries the choices of a <see cref="FileQuickPickProvider"/>: which files stay out of the list, how many it holds,
/// and what the mode shows.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record FileQuickPickOptions
{
	private IReadOnlyList<string> _excludeGlobs = [];
	private readonly int _maxFileCount = 50_000;

	private string _name = "Files";
	private string _placeholder = "Type the name of a file to open";
	private string _emptyText = "No matching files";

	/// <summary>The options with the default of every option.</summary>
	public static FileQuickPickOptions Default { get; } = new();

	/// <summary>
	/// The globs of the files and folders that stay out of the list, such as <c>bin</c>, <c>.git</c>,
	/// <c>*.tmp</c> or <c>**/docs/build</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">
	/// The assigned list, or an entry of it, is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">An entry of the assigned list is empty or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// A glob uses the wildcards <c>*</c>, which matches any run of characters
	/// within one name, and <c>?</c>, which matches one. A glob without a slash matches the name of a file or a folder
	/// at any depth, so <c>bin</c> excludes every folder of that name with everything below it, and a trailing slash,
	/// as in <c>bin/</c>, changes nothing.
	/// </para>
	/// <para>
	/// A glob with a slash before its last name, or at its start, is anchored at the root: it matches the path
	/// below the root, written with slashes, one segment at a time, and its segment <c>**</c> matches
	/// zero or more segments of the path. So <c>/bin</c> and <c>docs/build</c> match only the folder of that path
	/// at the root, <c>src/*/generated</c> matches the folders <c>generated</c> that lie one folder below <c>src</c>,
	/// <c>src/**/obj</c> matches <c>obj</c> at any depth below <c>src</c>, and a leading <c>**/</c>,
	/// as in <c>**/bin/**</c>, lets the rest match at any depth. A trailing <c>/**</c> adds nothing, because a folder
	/// excludes everything below it.
	/// </para>
	/// <para>
	/// The grammar is complete: <c>*</c>, <c>?</c>, <c>**</c> and the anchoring.
	/// </para>
	/// <para>
	/// Casing follows the path comparison that the provider receives.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> ExcludeGlobs
	{
		get => _excludeGlobs;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			foreach (string glob in value)
			{
				ArgumentNullException.ThrowIfNull(glob);
				ArgumentException.ThrowIfNullOrWhiteSpace(glob);
			}

			_excludeGlobs = [.. value];
		}
	}

	/// <summary>
	/// Whether the <c>.gitignore</c> files of the roots and of their subfolders keep files and folders out of the list;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The list reads the patterns with <see cref="GitIgnoreFilter"/>, applies them in the walk
	/// and to each change the watchers report, and builds the list again when a <c>.gitignore</c> changes.
	/// <see cref="ExcludeGlobs"/> applies as well, so a file stays out when either excludes it.
	/// </remarks>
	public bool HonorGitIgnore { get; init; }

	/// <summary>
	/// Judges each file and folder after the globs and the <c>.gitignore</c> files,
	/// or <see langword="null"/> to judge none; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The list holds the files that the filter shows at full strength
	/// and enters only the folders that it shows, so a dimmed file, which a tree shows marked, stays out, because a row
	/// of the quick pick is either listed and pickable or not listed. A host that gives the filter of its file tree
	/// here gets the same entries in both, and a call of <see cref="FileTreeEntryFilter.Invalidate"/> walks the roots
	/// again and raises <see cref="FileQuickPickProvider.FilesChanged"/>.
	/// </remarks>
	public FileTreeEntryFilter? EntryFilter { get; init; }

	/// <summary>
	/// Returns the paths of the files the host opened recently, from the oldest to the newest,
	/// or <see langword="null"/> to list none; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The recently opened group lists the files the user accepted in the mode first, then these files from the newest
	/// to the oldest, then the open documents. A path that names a file the list does not hold, and no open document,
	/// is left out, so a deleted file never shows. A path may repeat one of the other sources, and the file
	/// is listed once, at its first place.
	/// </para>
	/// <para>
	/// The hook runs on the dispatcher thread each time the mode lists, like the callback that lists
	/// the open documents, and a failure is reported and lists no history.
	/// </para>
	/// </remarks>
	public Func<IReadOnlyList<string>>? GetHistoryPaths { get; init; }

	/// <summary>
	/// Receives the diagnostics of the file watchers that the list creates,
	/// or <see langword="null"/> to log none; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The logger goes to each watcher of the default factory, which logs its start, a root it cannot watch
	/// and the failures it recovers from. A host that sets <see cref="CreateWatcher"/> passes a logger
	/// to its own watchers. The failures the provider contains itself still go to the <c>reportFault</c> callback
	/// of the provider.
	/// </remarks>
	public ILogger? Logger { get; init; }

	/// <summary>
	/// Reads the folders, the attributes and the <c>.gitignore</c> files of the list, or <see langword="null"/> to read
	/// the local disk.
	/// </summary>
	/// <remarks>
	/// A host with a virtual or remote file system implements <see cref="IFileTreeFileSystem"/> over the same files
	/// as its document store and sets <see cref="CreateWatcher"/> to watch them. The roots then name folders
	/// of that file system.
	/// </remarks>
	public IFileTreeFileSystem? FileSystem { get; init; }

	/// <summary>
	/// Creates the watcher of a root folder, or <see langword="null"/> to watch the local disk
	/// with a <see cref="FileWatcher"/>; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A host that sets <see cref="FileSystem"/> to something other than the local
	/// disk sets this too, because the default watcher listens to the operating system. The factory returns
	/// an unstarted watcher, as <see cref="FileWatcherFactory"/> describes.
	/// </remarks>
	public FileWatcherFactory? CreateWatcher { get; init; }

	/// <summary>The largest number of files the list holds across all roots; the default is 50,000.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	/// <remarks>
	/// The roots are walked in the order the provider got them, and each takes what the earlier ones left,
	/// so an earlier root can fill the list and leave none for a later one. A file that is created while the list
	/// is full is ignored. Within a root, the files that the walk meets first stay.
	/// </remarks>
	public int MaxFileCount
	{
		get => _maxFileCount;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_maxFileCount = value;
		}
	}

	/// <summary>
	/// The text shown at the right edge of a row whose document has unsaved changes,
	/// or <see langword="null"/> to show none.
	/// </summary>
	/// <remarks>
	/// The default is "unsaved", the text of the mode that lists open tabs, so the two modes agree.
	/// The row also carries <see cref="OpenTabDescriptor.UnsavedIconKey"/>, which a host maps to an image.
	/// </remarks>
	public string? UnsavedText { get; init; } = "unsaved";

	/// <summary>The name of the mode, which the list of modes shows; the default is "Files".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Name
	{
		get => _name;
		init => _name = value ?? throw new ArgumentNullException(nameof(Name));
	}

	/// <summary>
	/// The hint shown in the empty text box while the mode is active; the default is "Type the name of a file to open".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Placeholder
	{
		get => _placeholder;
		init => _placeholder = value ?? throw new ArgumentNullException(nameof(Placeholder));
	}

	/// <summary>The text of the row that a query without a match leaves; the default is "No matching files".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string EmptyText
	{
		get => _emptyText;
		init => _emptyText = value ?? throw new ArgumentNullException(nameof(EmptyText));
	}

	/// <summary>
	/// The text of the separator above the recently opened files and the open documents,
	/// or <see langword="null"/> to draw none; the default is "recently opened".
	/// </summary>
	public string? RecentGroupLabel { get; init; } = "recently opened";

	/// <summary>
	/// The text of the separator above the other files,
	/// or <see langword="null"/> to draw none; the default is "file results".
	/// </summary>
	public string? FileGroupLabel { get; init; } = "file results";
}
