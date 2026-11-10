using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Compares, hashes and orders document URIs under the rules of one <see cref="DocumentIdentityPolicy"/>.</summary>
/// <remarks>
/// Equality, hash code and order all read one comparison key per URI, so they cannot disagree: documents that compare equal hash alike and sort
/// next to each other. The order is ordinal over the keys and is not an order of the paths on disk, and a <see langword="null"/> URI sorts first.
/// The comparer is immutable, so it is safe to share between threads.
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
		foreach ((string root, LocalPathComparisonPolicy policy) in volumes.OrderBy(volume => volume.Key.Length).ThenBy(volume => volume.Key, StringComparer.Ordinal))
		{
			VolumeEntry parent = Descend(_defaultEntry, root, out string below);
			parent.Children.Add(new VolumeEntry(below, Join(parent.Prefix, Fold(below, parent.Comparison)), policy));
		}
	}

	/// <summary>Determines whether two URIs name one document.</summary>
	/// <param name="x">The first URI, or <see langword="null"/>.</param>
	/// <param name="y">The second URI, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when both are <see langword="null"/> or both name one document under the policy; otherwise, <see langword="false"/>.
	/// </returns>
	public bool Equals(DocumentUri? x, DocumentUri? y)
	{
		if (ReferenceEquals(x, y))
			return true;

		if (x is null || y is null)
			return false;

		return string.Equals(GetKey(x), GetKey(y), StringComparison.Ordinal);
	}

	/// <summary>Gets the hash code of the document a URI names, which is the same for every spelling the policy treats as equal.</summary>
	/// <param name="obj">The URI.</param>
	/// <returns>The hash code.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="obj"/> is <see langword="null"/>.</exception>
	public int GetHashCode(DocumentUri obj)
	{
		ArgumentNullException.ThrowIfNull(obj);
		return StringComparer.Ordinal.GetHashCode(GetKey(obj));
	}

	/// <summary>
	/// Orders two URIs by their comparison keys, so the order is zero exactly when <see cref="Equals(DocumentUri, DocumentUri)"/> is true.
	/// </summary>
	/// <param name="x">The first URI, or <see langword="null"/>.</param>
	/// <param name="y">The second URI, or <see langword="null"/>.</param>
	/// <returns>A negative number when <paramref name="x"/> sorts first, zero when they name one document, and a positive number otherwise.</returns>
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

	private string GetKey(DocumentUri uri)
	{
		if (uri.LocalPath is not { } path)
			return uri.ToString();

		VolumeEntry entry = Descend(_defaultEntry, path, out string below);

		return FileKeyPrefix + (below.Length == 0 ? entry.Prefix : Join(entry.Prefix, Fold(below, entry.Comparison)));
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
