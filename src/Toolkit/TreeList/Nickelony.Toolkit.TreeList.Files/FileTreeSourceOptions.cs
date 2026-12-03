namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Stores how a file tree source lists a folder and follows its changes.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record FileTreeSourceOptions
{
	private readonly TimeSpan _echoWindow = TimeSpan.FromSeconds(1.5);
	private readonly int _maxFilterMatches = 500;

	/// <summary>The options with every default value.</summary>
	public static FileTreeSourceOptions Default { get; } = new();

	/// <summary>
	/// Whether a chain of folders that each hold exactly one folder shows as one row;
	/// defaults to <see langword="true"/>.
	/// </summary>
	public bool CompactFolders { get; init; } = true;

	/// <summary>
	/// Whether the root folder is the one top-level item, so its content sits one level down, or the content
	/// is the top level; defaults to <see langword="false"/>.
	/// </summary>
	public bool ShowRoot { get; init; }

	/// <summary>The globs of the entries to leave out, or <see langword="null"/> to list everything.</summary>
	public PathGlobFilter? PathFilter { get; init; }

	/// <summary>
	/// Creates the filter of the <c>.gitignore</c> rules
	/// that leave entries out, or <see langword="null"/> to ignore none.
	/// </summary>
	/// <remarks>
	/// A <see cref="GitIgnoreFilter"/> caches the rules it reads, so the source calls the factory
	/// again on <see cref="FileTreeSource.Refresh"/> and when a batch of the watcher names a <c>.gitignore</c> file,
	/// and then reloads the folders that were listed. The factory is called on any thread and returns a new filter
	/// each time.
	/// </remarks>
	public Func<GitIgnoreFilter>? CreateGitIgnore { get; init; }

	/// <summary>
	/// Judges each entry after the globs and the ignore rules, or <see langword="null"/> to judge none.
	/// </summary>
	/// <remarks>
	/// A call of <see cref="FileTreeEntryFilter.Invalidate"/> reloads the folders that are open,
	/// keeping their expand state, selection and current row. A hidden entry stays out, and a dimmed entry is a row
	/// that the controller draws muted, as is every entry below a dimmed folder. The source subscribes to the filter
	/// and lets go of it when it is disposed.
	/// </remarks>
	public FileTreeEntryFilter? EntryFilter { get; init; }

	/// <summary>
	/// The rules that nest a file under another file of its folder, or <see langword="null"/> to list every file
	/// in its folder.
	/// </summary>
	/// <remarks>
	/// The nested files become the child rows of the file they nest under.
	/// </remarks>
	public FileNestingPolicy? Nesting { get; init; }

	/// <summary>
	/// The most matches that a search for a filter text returns, because the controller loads the folders
	/// above each of them; defaults to <c>500</c>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	/// <remarks>
	/// The best matches come first.
	/// </remarks>
	public int MaxFilterMatches
	{
		get => _maxFilterMatches;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, 0);
			_maxFilterMatches = value;
		}
	}

	/// <summary>How paths compare; defaults to <see cref="LocalPathComparisonPolicy.ForCurrentPlatform"/>.</summary>
	public LocalPathComparisonPolicy PathComparison { get; init; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	/// <summary>
	/// How long a path that the tree itself changed stays expected, so the echo of that change
	/// from the watcher reloads nothing; defaults to 1.5 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public TimeSpan EchoWindow
	{
		get => _echoWindow;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_echoWindow = value;
		}
	}
}
