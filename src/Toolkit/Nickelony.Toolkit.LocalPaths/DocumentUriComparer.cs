using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Compares, hashes and orders document URIs under the rules of one <see cref="DocumentIdentityPolicy"/>.
/// </summary>
/// <remarks>
/// Equality, hash code and order all read one comparison key per URI, so they cannot disagree: documents that compare
/// equal hash alike and sort next to each other. The order is ordinal over the keys and is not an order
/// of the paths on disk, and a <see langword="null"/> URI sorts first. On Windows the drive letter, and the server
/// and the share of a UNC path, ignore case whichever rule the policy sets. The comparer is immutable, so it is safe
/// to share between threads.
/// </remarks>
public sealed class DocumentUriComparer : IEqualityComparer<DocumentUri>, IComparer<DocumentUri>
{
	private const string FileKeyPrefix = "file:";

	private readonly VolumeEntry _defaultEntry;

	internal DocumentUriComparer(LocalPathComparisonPolicy fileDefault, IReadOnlyDictionary<string, LocalPathComparisonPolicy> volumes)
	{
		_defaultEntry = new VolumeEntry(string.Empty, string.Empty, fileDefault);

		// A root is placed below the volumes that contain it, so the shorter roots go first. Within one length the order is ordinal, which
		// makes the tree the same for the same volumes.
		foreach (
			(string root, LocalPathComparisonPolicy policy) in volumes
				.OrderBy(volume => volume.Key.Length)
				.ThenBy(volume => volume.Key, StringComparer.Ordinal)
		)
		{
			VolumeEntry parent = Descend(_defaultEntry, FoldVolumeDesignator(root), out string below);
			parent.Children.Add(new VolumeEntry(below, Join(parent.Prefix, Fold(below, parent.Comparison)), policy));
		}
	}

	/// <summary>Determines whether two URIs name one document.</summary>
	/// <param name="x">The first URI, or <see langword="null"/>.</param>
	/// <param name="y">The second URI, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when both are <see langword="null"/> or both name one document
	/// under the policy; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(DocumentUri? x, DocumentUri? y)
	{
		if (ReferenceEquals(x, y))
			return true;

		if (x is null || y is null)
			return false;

		return string.Equals(GetKey(x), GetKey(y), StringComparison.Ordinal);
	}

	/// <summary>
	/// Returns the hash code of the document a URI names, which is the same for every spelling the policy treats
	/// as equal.
	/// </summary>
	/// <param name="obj">The URI.</param>
	/// <returns>The hash code.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="obj"/> is <see langword="null"/>.</exception>
	public int GetHashCode(DocumentUri obj)
	{
		ArgumentNullException.ThrowIfNull(obj);
		return StringComparer.Ordinal.GetHashCode(GetKey(obj));
	}

	/// <summary>
	/// Orders two URIs by their comparison keys, so the order is zero exactly
	/// when <see cref="Equals(DocumentUri, DocumentUri)"/> is true.
	/// </summary>
	/// <param name="x">The first URI, or <see langword="null"/>.</param>
	/// <param name="y">The second URI, or <see langword="null"/>.</param>
	/// <returns>
	/// A negative number when <paramref name="x"/> sorts first, zero when they name one document, and a positive
	/// number otherwise.
	/// </returns>
	public int Compare(DocumentUri? x, DocumentUri? y)
	{
		if (ReferenceEquals(x, y))
			return 0;

		if (x is null)
			return -1;

		if (y is null)
			return 1;

		return string.CompareOrdinal(GetKey(x), GetKey(y));
	}

	/// <summary>
	/// Determines whether a local path is a folder itself or lies beneath it, by the case rule of the volume that holds
	/// each part.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to test.</param>
	/// <param name="normalizedFolder">
	/// The normalized folder, which ends in a separator only when it is a drive root.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the folder or continues
	/// it past a directory separator; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedFolder"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Each folder name is compared by the rule of the volume that holds it. A folder inside a case-sensitive
	/// volume therefore holds no document under a case variant of its name, and a folder above a nested volume holds
	/// the documents of that volume, wherever the enclosing rule reads the nested root. A sibling that shares a name
	/// prefix with the folder is not beneath it.
	/// </remarks>
	public bool IsFolderOrDescendant(string normalizedPath, string normalizedFolder)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		return IsKeyBeneath(GetPathKey(normalizedPath), GetPathKey(normalizedFolder));
	}

	/// <summary>
	/// Determines whether the final target of a path is the final target of a folder or lies beneath it, by the case rule
	/// of the volume that holds each part.
	/// </summary>
	/// <param name="path">The fully qualified path to test, which need not exist.</param>
	/// <param name="folder">The fully qualified folder.</param>
	/// <returns>
	/// <see langword="true"/> when the final target of the path equals the final target of the folder or continues
	/// it past a directory separator; <see langword="false"/> when it leads elsewhere, and when either final target
	/// cannot be read.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="folder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The same test as <see cref="LocalPath.IsFolderOrDescendantThroughLinks"/>, with the case rule read from the volume of each part
	/// instead of one policy. A path or a folder that is relative or cannot be normalized is outside, as one whose links cannot be
	/// followed is.
	/// </remarks>
	public bool IsFolderOrDescendantThroughLinks(string path, string folder)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(folder);

		return LocalPath.TryGetFinalPath(path, out string finalPath)
			&& LocalPath.TryGetFinalPath(folder, out string finalFolder)
			&& IsFolderOrDescendant(finalPath, finalFolder);
	}

	/// <summary>
	/// Returns the part of a local path below a folder, under the case rule of the volume that holds each part.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to measure.</param>
	/// <param name="normalizedFolder">
	/// The normalized folder, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="relativePath">
	/// The path below the folder, written with the separators of the platform and the casing of the path,
	/// which is empty when the path is the folder itself and when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the folder
	/// or lies beneath it, as <see cref="IsFolderOrDescendant"/> decides; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedFolder"/> is <see langword="null"/>.
	/// </exception>
	public bool TryGetRelativePath(string normalizedPath, string normalizedFolder, out string relativePath)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		relativePath = string.Empty;

		string folderKey = GetPathKey(normalizedFolder);

		if (!IsKeyBeneath(GetPathKey(normalizedPath), folderKey))
			return false;

		// A key folds each character to one character, so the folder takes as many characters of the path as it has of its own.
		if (normalizedPath.Length > normalizedFolder.Length)
		{
			relativePath = normalizedPath[
				(Path.EndsInDirectorySeparator(normalizedFolder) ? normalizedFolder.Length : normalizedFolder.Length + 1)..
			];
		}

		return true;
	}

	private string GetKey(DocumentUri uri) => uri.LocalPath is { } path ? FileKeyPrefix + GetPathKey(path) : uri.ToString();

	private string GetPathKey(string path)
	{
		VolumeEntry entry = Descend(_defaultEntry, FoldVolumeDesignator(path), out string below);
		return below.Length == 0 ? entry.Prefix : Join(entry.Prefix, Fold(below, entry.Comparison));
	}

	// A drive root already ends with its separator, and any other folder needs one right after it, so a sibling that shares its name prefix
	// cannot match.
	private static bool IsKeyBeneath(string pathKey, string folderKey)
	{
		if (!pathKey.StartsWith(folderKey, StringComparison.Ordinal))
			return false;

		return pathKey.Length == folderKey.Length
			|| Path.EndsInDirectorySeparator(folderKey)
			|| pathKey[folderKey.Length] == Path.DirectorySeparatorChar;
	}

	// Finds the innermost volume that contains the path, or the default entry outside every volume, and returns what is left of the path below its root.
	private static VolumeEntry Descend(VolumeEntry start, string path, out string below)
	{
		VolumeEntry entry = start;
		below = path;

		while (TryEnter(entry, path: below, out VolumeEntry? child, below: out string rest))
		{
			entry = child;
			below = rest;
		}

		return entry;
	}

	// A root is found by the case rule of the entry that holds it, because that entry resolves the name of the root.
	private static bool TryEnter(VolumeEntry entry, string path, [NotNullWhen(true)] out VolumeEntry? child, out string below)
	{
		foreach (VolumeEntry candidate in entry.Children)
		{
			if (TryStripRoot(path, root: candidate.RelativeRoot, comparison: entry.Comparison.Comparison, out below))
			{
				child = candidate;
				return true;
			}
		}

		child = null;
		below = path;

		return false;
	}

	private static bool TryStripRoot(string path, string root, StringComparison comparison, out string below)
	{
		below = string.Empty;

		if (!path.StartsWith(root, comparison))
			return false;

		if (path.Length == root.Length)
			return true;

		int start = root.Length;

		// A drive or filesystem root ends with its separator already, and any other root needs one right after it, so a sibling that shares
		// its name prefix cannot match.
		if (!Path.EndsInDirectorySeparator(root))
		{
			if (path[start] != Path.DirectorySeparatorChar)
				return false;

			start++;
		}

		below = path[start..];
		return true;
	}

	private static string Fold(string text, LocalPathComparisonPolicy comparison) => comparison.IgnoreCase ? text.ToUpperInvariant() : text;

	// Windows reads the drive letter, and the server and the share of a UNC path, without regard to case whatever the rule of the folders below
	// them, so the designator folds under every policy and a case-sensitive default cannot split one drive in two. Each character folds to one
	// character, which keeps the key as long as the path.
	private static string FoldVolumeDesignator(string path)
	{
		if (!OperatingSystem.IsWindows())
			return path;

		int length = GetVolumeDesignatorLength(path);

		return length == 0 ? path : string.Concat(path[..length].ToUpperInvariant(), path.AsSpan(length));
	}

	// The length of the leading "C:" or "\\server\share" of a normalized path, or zero when the path starts with neither.
	private static int GetVolumeDesignatorLength(string path)
	{
		if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
			return 2;

		if (path.Length < 2 || path[0] != '\\' || path[1] != '\\')
			return 0;

		int serverEnd = path.IndexOf('\\', 2);

		if (serverEnd < 0)
			return path.Length;

		int shareEnd = path.IndexOf('\\', serverEnd + 1);

		return shareEnd < 0 ? path.Length : shareEnd;
	}

	private static string Join(string prefix, string tail)
	{
		if (prefix.Length == 0)
			return tail;

		return Path.EndsInDirectorySeparator(prefix) ? prefix + tail : prefix + Path.DirectorySeparatorChar + tail;
	}

	// One node of the tree of volumes: the part of a file system that follows one case rule, with the volumes declared inside it as children.
	// RelativeRoot is the root as the enclosing entry spells it, and Prefix is the canonical spelling of the whole root, which every key below it begins with.
	private sealed class VolumeEntry(string relativeRoot, string prefix, LocalPathComparisonPolicy comparison)
	{
		internal string RelativeRoot { get; } = relativeRoot;

		internal string Prefix { get; } = prefix;

		internal LocalPathComparisonPolicy Comparison { get; } = comparison;

		internal List<VolumeEntry> Children { get; } = [];
	}
}
