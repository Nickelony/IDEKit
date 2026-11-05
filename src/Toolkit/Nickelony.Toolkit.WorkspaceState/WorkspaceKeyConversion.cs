using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Maps the path of a document to its key in the state of a workspace, and a key back to the path.</summary>
/// <remarks>
/// A document below the root folder is keyed by its path from the root, written with slashes, so a workspace that is copied or moved keeps its
/// keys. A document elsewhere is keyed by its normalized full path, which a relative key never equals, because a relative key is not fully
/// qualified.
/// </remarks>
internal static class WorkspaceKeyConversion
{
	/// <summary>Maps a fully qualified path to its key.</summary>
	/// <param name="normalizedRootFolderPath">The normalized root folder of the workspace.</param>
	/// <param name="filePath">The path of the document.</param>
	/// <param name="comparison">The policy that decides whether the path lies below the root folder.</param>
	/// <param name="key">The key; empty when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="false"/> when the path is blank, relative or unnormalizable, or names the root folder itself, which is no document.
	/// </returns>
	internal static bool TryGetKey(string normalizedRootFolderPath, string filePath, LocalPathComparisonPolicy comparison, out string key)
	{
		key = string.Empty;

		if (!LocalPath.TryNormalize(filePath, out string normalized))
			return false;

		if (!LocalPath.IsDirectoryOrDescendant(normalized, normalizedRootFolderPath, comparison))
		{
			key = normalized;
			return true;
		}

		string below = normalized[normalizedRootFolderPath.Length..].TrimStart(Path.DirectorySeparatorChar);

		if (below.Length == 0)
			return false;

		key = Path.DirectorySeparatorChar == '/' ? below : below.Replace(Path.DirectorySeparatorChar, '/');
		return true;
	}

	/// <summary>Maps a key back to the normalized path of its document.</summary>
	/// <param name="normalizedRootFolderPath">The normalized root folder of the workspace.</param>
	/// <param name="key">The key to map.</param>
	/// <param name="comparison">The policy that decides whether a relative key stays below the root folder.</param>
	/// <param name="filePath">The normalized path; empty when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="false"/> when the key is blank, unnormalizable, or a relative key that leaves the root folder.
	/// </returns>
	internal static bool TryGetFilePath(string normalizedRootFolderPath, string key, LocalPathComparisonPolicy comparison, out string filePath)
	{
		filePath = string.Empty;

		if (string.IsNullOrWhiteSpace(key))
			return false;

		if (Path.IsPathFullyQualified(key))
			return LocalPath.TryNormalize(key, out filePath);

		string below = Path.DirectorySeparatorChar == '/' ? key : key.Replace('/', Path.DirectorySeparatorChar);

		if (
			!LocalPath.TryNormalize(Path.Combine(normalizedRootFolderPath, below), out string normalized)
			|| normalized.Length <= normalizedRootFolderPath.Length
			|| !LocalPath.IsDirectoryOrDescendant(normalized, normalizedRootFolderPath, comparison)
		)
		{
			return false;
		}

		filePath = normalized;
		return true;
	}
}
