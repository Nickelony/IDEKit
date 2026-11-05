using System.IO.Enumeration;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Resolves a path to the casing its files and folders have on disk.</summary>
/// <remarks>
/// A path written in another casing, such as one typed on Windows, then opens on a case-sensitive file system. Where a folder holds several
/// spellings of one name, the spelling named wins, and otherwise the first in ordinal order, whatever order the folder lists them in.
/// <see cref="Uncached"/> lists on every call, so it sees every change on disk and is safe to share between threads. A new instance lists each
/// folder once and keeps the listing, so a file created later stays unseen by that instance, and it is not safe to share between threads;
/// use one for a phase that writes no file.
/// </remarks>
public sealed class LocalPathResolver
{
	private static readonly EnumerationOptions s_entryOptions = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

	private readonly Dictionary<string, string[]?>? _listings;

	/// <summary>Initializes a resolver that lists each folder at most once.</summary>
	public LocalPathResolver()
		: this(cacheListings: true) { }

	private LocalPathResolver(bool cacheListings) => _listings = cacheListings ? new Dictionary<string, string[]?>(StringComparer.Ordinal) : null;

	/// <summary>Gets the resolver that keeps no listing, so it sees every change on disk and is safe to share.</summary>
	public static LocalPathResolver Uncached { get; } = new(cacheListings: false);

	/// <summary>The number of folder listings this resolver has read, which stays 0 for <see cref="Uncached"/>.</summary>
	internal int ListingCount { get; private set; }

	/// <summary>Resolves a path with each segment in its on-disk casing.</summary>
	/// <param name="path">The path to resolve. A relative path resolves against the current directory.</param>
	/// <returns>
	/// The full path, or <paramref name="path"/> unchanged when it is empty, whitespace-only, or not a valid path on this platform.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A segment that does not exist, such as an output file about to be created, keeps its input casing, and resolution continues below it.
	/// </remarks>
	public string Resolve(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		if (string.IsNullOrWhiteSpace(path))
			return path;

		string fullPath;

		try
		{
			fullPath = Path.GetFullPath(path);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
		{
			return path;
		}

		string root = Path.GetPathRoot(fullPath) ?? string.Empty;

		if (root.Length == 0)
			return fullPath;

		string current = root;

		string[] segments = fullPath[root.Length..]
			.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

		foreach (string segment in segments)
			current = ResolveEntry(current, segment);

		return current;
	}

	/// <summary>Resolves the name of a file or folder inside a folder whose path is already resolved.</summary>
	/// <param name="folderPath">The path of the folder that holds the entry.</param>
	/// <param name="name">The name of the entry, without a separator.</param>
	/// <returns>
	/// The path of the entry in its on-disk casing, or <paramref name="folderPath"/> joined with <paramref name="name"/> as written when no
	/// entry has that name or the folder cannot be listed.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Only the one folder is listed, so a caller that holds a resolved folder spares the walk from the root.
	/// </remarks>
	public string ResolveEntry(string folderPath, string name)
	{
		ArgumentNullException.ThrowIfNull(folderPath);
		ArgumentNullException.ThrowIfNull(name);

		string[]? names = NamesIn(folderPath, name);

		if (names is not null && ChooseEntry(names, name) is { } entryName)
			return Path.Combine(folderPath, entryName);

		return Path.Combine(folderPath, name);
	}

	/// <summary>Chooses the entry a name denotes without regard to case, or <see langword="null"/> when none does.</summary>
	/// <remarks>
	/// An exact spelling wins, so a case-sensitive system opens the one named, and otherwise the ordinal-first variant, whatever the order of
	/// <paramref name="names"/>.
	/// </remarks>
	internal static string? ChooseEntry(IEnumerable<string> names, string name)
	{
		string? chosen = null;

		foreach (string candidate in names)
		{
			if (!candidate.Equals(name, StringComparison.OrdinalIgnoreCase))
				continue;

			if (candidate.Equals(name, StringComparison.Ordinal))
				return candidate;

			if (chosen is null || string.CompareOrdinal(candidate, chosen) < 0)
				chosen = candidate;
		}

		return chosen;
	}

	// A resolver that keeps listings reads every name of the folder once, and remembers a folder it could not list.
	private string[]? NamesIn(string folderPath, string name)
	{
		if (_listings is null)
			return ListNames(folderPath, name);

		if (!_listings.TryGetValue(folderPath, out string[]? names))
		{
			names = ListNames(folderPath, name: null);
			_listings.Add(folderPath, names);
			ListingCount++;
		}

		return names;
	}

	private static string[]? ListNames(string folderPath, string? name)
	{
		try
		{
			// The name is compared literally, so a name holding '*' or '?', legal on Unix, matches only itself.
			var entries = new FileSystemEnumerable<string>(folderPath, (ref FileSystemEntry entry) => entry.FileName.ToString(), s_entryOptions)
			{
				ShouldIncludePredicate = (ref FileSystemEntry entry) => name is null || entry.FileName.Equals(name, StringComparison.OrdinalIgnoreCase),
			};

			return [.. entries];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			// The folder is missing or inaccessible, so the caller keeps the requested casing.
			return null;
		}
	}
}
