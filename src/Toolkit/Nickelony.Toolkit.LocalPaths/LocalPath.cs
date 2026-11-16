using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Normalizes local file-system paths into the one spelling used as its identity.</summary>
/// <remarks>
/// A path is normalized for identity, so it must be fully qualified: a relative path
/// would resolve against the process's current directory and bind the path's identity to ambient process state.
/// A normalized path is a full path with unified separators and no trailing separator. It preserves the input
/// casing and is not Unicode-normalized, so it is a display and protocol value rather than a case-insensitive key:
/// compare normalized paths with the <see cref="LocalPathComparisonPolicy"/> of the host.
/// </remarks>
public static class LocalPath
{
	/// <summary>Normalizes a fully qualified local path.</summary>
	/// <param name="path">The fully qualified path to normalize.</param>
	/// <returns>The normalized path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="path"/> is empty, whitespace-only, relative, or invalid on the current platform.
	/// </exception>
	/// <exception cref="PathTooLongException">
	/// The resolved path exceeds the platform-specific maximum length.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// <paramref name="path"/> contains a colon that is not part of a volume identifier, or names a device on Windows.
	/// </exception>
	/// <remarks>
	/// On Windows the colon of an alternate data stream (<c>c:\a.lua:stream</c>) and a path that the operating
	/// system resolves to a device (<c>c:\NUL</c>) throw. The check asks the operating system and keeps
	/// no list of device names. An extended-length path (<c>\\?\C:\a.lua</c>, <c>\\?\UNC\server\share\a.lua</c>)
	/// returns as the standard path of the same file, and one that names a volume without a drive letter
	/// or a share throws, as does an NT path (<c>\??\C:\a.lua</c>).
	/// </remarks>
	public static string Normalize(string path) => Normalize(path, nameof(path));

	/// <summary>Tries to normalize a local path without throwing for invalid input.</summary>
	/// <param name="path">The path to normalize.</param>
	/// <param name="normalizedPath">The normalized path when successful; otherwise, an empty string.</param>
	/// <returns>
	/// <see langword="true"/> when the path is fully qualified and could be normalized;
	/// <see langword="false"/> for a <see langword="null"/>, blank, relative, or unnormalizable path.
	/// </returns>
	public static bool TryNormalize(string? path, out string normalizedPath)
	{
		normalizedPath = string.Empty;

		if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
			return false;

		try
		{
			normalizedPath = Normalize(path, nameof(path));
			return true;
		}
		catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
		{
			return false;
		}
	}

	/// <summary>
	/// Validates and normalizes a list of root folders, rejecting the roots that one volume treats as one folder.
	/// </summary>
	/// <param name="rootPaths">The root folders to normalize.</param>
	/// <param name="identity">
	/// The policy that decides which roots are duplicates, by the case rule of the volume that holds each root.
	/// </param>
	/// <param name="rootPathsExpression">
	/// The argument expression of <paramref name="rootPaths"/>, which the compiler supplies and the exceptions
	/// report as the parameter name, so a constructor that forwards its own parameter reports that parameter.
	/// A caller omits it.
	/// </param>
	/// <returns>The normalized root paths in caller order, which preserve the caller's casing.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootPaths"/> or <paramref name="identity"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rootPaths"/> contains a <see langword="null"/>, empty, whitespace-only, relative,
	/// or duplicate entry, where duplicates follow <paramref name="identity"/>.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// An entry names a stream or a device on Windows, as <see cref="Normalize(string)"/> rejects.
	/// </exception>
	/// <remarks>
	/// Two roots that differ only by case are one folder on a volume that the policy declares case-insensitive and two
	/// folders on a volume that it declares case-sensitive. An empty list is valid and names no root folder.
	/// </remarks>
	public static IReadOnlyList<string> NormalizeRoots(
		IReadOnlyList<string> rootPaths,
		DocumentIdentityPolicy identity,
		[CallerArgumentExpression(nameof(rootPaths))] string? rootPathsExpression = null
	)
	{
		ArgumentNullException.ThrowIfNull(rootPaths, rootPathsExpression ?? nameof(rootPaths));
		ArgumentNullException.ThrowIfNull(identity);

		string paramName = rootPathsExpression ?? nameof(rootPaths);

		string[] normalizedRootPaths = new string[rootPaths.Count];
		var seenRootPaths = new HashSet<DocumentUri>(identity.Comparer);

		for (int i = 0; i < rootPaths.Count; i++)
		{
			string rootPath = rootPaths[i];

			if (string.IsNullOrWhiteSpace(rootPath))
				throw new ArgumentException("Root folder paths must not be null, empty, or whitespace-only.", paramName);

			if (!Path.IsPathFullyQualified(rootPath))
				throw new ArgumentException($"The root folder path '{rootPath}' must be fully qualified.", paramName);

			string normalizedRootPath = Normalize(rootPath, paramName);

			if (!seenRootPaths.Add(DocumentUri.FromLocalPath(normalizedRootPath)))
				throw new ArgumentException($"The root folder list contains the duplicate path '{normalizedRootPath}'.", paramName);

			normalizedRootPaths[i] = normalizedRootPath;
		}

		return normalizedRootPaths;
	}

	/// <summary>Determines whether a normalized path is a directory itself or lies beneath it.</summary>
	/// <param name="normalizedPath">The normalized path to test.</param>
	/// <param name="normalizedDirectory">
	/// The normalized directory, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="comparison">The policy that decides whether two spellings name one location.</param>
	/// <returns>
	/// <see langword="true"/> when the path equals the directory or continues
	/// it past a directory separator; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedDirectory"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A sibling that shares a name prefix with the directory is not beneath it. Both arguments must be normalized:
	/// a path that spells a separator with the alternate character, where the platform has one, does not continue
	/// the directory.
	/// </remarks>
	public static bool IsDirectoryOrDescendant(string normalizedPath, string normalizedDirectory, LocalPathComparisonPolicy comparison)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedDirectory);

		if (!normalizedPath.StartsWith(normalizedDirectory, comparison.Comparison))
			return false;

		// A drive root already ends with a separator, and any other directory, a share root included, needs a separator right after it
		// so a sibling that shares its name prefix cannot match.
		return normalizedPath.Length == normalizedDirectory.Length
			|| Path.EndsInDirectorySeparator(normalizedDirectory)
			|| normalizedPath[normalizedDirectory.Length] == Path.DirectorySeparatorChar;
	}

	/// <summary>
	/// Gets the part of a normalized path below a normalized directory, written with the separators of the platform.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to measure.</param>
	/// <param name="normalizedDirectory">
	/// The normalized directory, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="comparison">The policy that decides whether two spellings name one location.</param>
	/// <param name="relativePath">
	/// The path below the directory, which is empty when the path is the directory itself and when the method
	/// returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the directory
	/// or lies beneath it, as <see cref="IsDirectoryOrDescendant"/> decides; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedDirectory"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The policy decides which paths lie beneath the directory,
	/// whereas <see cref="Path.GetRelativePath(string, string)"/> compares ordinally on a Unix-like system and walks
	/// up with <c>..</c> instead of reporting a path outside. The remainder keeps the casing of the path.
	/// </remarks>
	public static bool TryGetRelativePath(
		string normalizedPath,
		string normalizedDirectory,
		LocalPathComparisonPolicy comparison,
		out string relativePath
	)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedDirectory);

		relativePath = string.Empty;

		if (!IsDirectoryOrDescendant(normalizedPath, normalizedDirectory, comparison))
			return false;

		if (normalizedPath.Length > normalizedDirectory.Length)
		{
			int start = Path.EndsInDirectorySeparator(normalizedDirectory) ? normalizedDirectory.Length : normalizedDirectory.Length + 1;
			relativePath = normalizedPath[start..];
		}

		return true;
	}

	/// <summary>
	/// Gets the part of a normalized path below a normalized directory, written with slashes on every platform.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to measure.</param>
	/// <param name="normalizedDirectory">
	/// The normalized directory, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="comparison">The policy that decides whether two spellings name one location.</param>
	/// <param name="relativePath">
	/// The path below the directory, which is empty when the path is the directory itself and when the method
	/// returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the directory
	/// or lies beneath it; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedDirectory"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The slash form suits a key or a glob that must read the same on every platform. Only the directory separator
	/// turns into a slash, so on a Unix-like system a backslash stays part of a file name.
	/// </remarks>
	public static bool TryGetRelativePathWithSlashes(
		string normalizedPath,
		string normalizedDirectory,
		LocalPathComparisonPolicy comparison,
		out string relativePath
	)
	{
		bool isBelow = TryGetRelativePath(normalizedPath, normalizedDirectory, comparison, out relativePath);

		if (Path.DirectorySeparatorChar != '/')
			relativePath = relativePath.Replace(Path.DirectorySeparatorChar, '/');

		return isBelow;
	}

	/// <summary>
	/// Moves a normalized path from one directory onto another, keeping the part below the directory.
	/// </summary>
	/// <param name="normalizedPath">
	/// The normalized path to move, which is the source directory or lies beneath it.
	/// </param>
	/// <param name="normalizedSourceDirectory">The normalized directory that the path lies beneath.</param>
	/// <param name="destinationDirectory">The directory that takes its place, which is used as given.</param>
	/// <param name="comparison">The policy that decides whether the path lies beneath the source directory.</param>
	/// <returns>The destination directory joined with the part of the path below the source directory.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/>, <paramref name="normalizedSourceDirectory"/>
	/// or <paramref name="destinationDirectory"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="normalizedPath"/> is neither <paramref name="normalizedSourceDirectory"/> nor beneath it.
	/// </exception>
	public static string Rebase(
		string normalizedPath,
		string normalizedSourceDirectory,
		string destinationDirectory,
		LocalPathComparisonPolicy comparison
	)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedSourceDirectory);
		ArgumentNullException.ThrowIfNull(destinationDirectory);

		if (!TryGetRelativePath(normalizedPath, normalizedDirectory: normalizedSourceDirectory, comparison, out string relativePath))
		{
			throw new ArgumentException(
				$"The path '{normalizedPath}' is neither '{normalizedSourceDirectory}' nor beneath it.",
				nameof(normalizedPath)
			);
		}

		return Path.Combine(destinationDirectory, relativePath);
	}

	/// <summary>
	/// Describes a folder by its path below the root folder that holds it, for a list that shows where a file lives.
	/// </summary>
	/// <param name="normalizedRoots">The normalized root folders.</param>
	/// <param name="normalizedFolder">The normalized folder to describe.</param>
	/// <param name="comparison">The policy that decides whether two spellings name one location.</param>
	/// <returns>
	/// The path below the first root that holds the folder, written with slashes, with the name of the root in front
	/// when there are several roots. A root itself is <see langword="null"/> when there is one root and its name
	/// when there are several. A folder that no root holds is its normalized path.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedRoots"/>, an entry of it or <paramref name="normalizedFolder"/>
	/// is <see langword="null"/>.
	/// </exception>
	public static string? DescribeFolder(IReadOnlyList<string> normalizedRoots, string normalizedFolder, LocalPathComparisonPolicy comparison)
	{
		ArgumentNullException.ThrowIfNull(normalizedRoots);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		foreach (string root in normalizedRoots)
		{
			ArgumentNullException.ThrowIfNull(root, nameof(normalizedRoots));

			if (
				TryGetRelativePathWithSlashes(normalizedPath: normalizedFolder, normalizedDirectory: root, comparison, relativePath: out string below)
			)
			{
				return DescribeBelow(normalizedRoots, root, below);
			}
		}

		return normalizedFolder;
	}

	/// <summary>
	/// Describes a folder by its path below the root folder that holds it, reading each folder name by the rule
	/// of the volume that holds it.
	/// </summary>
	/// <param name="normalizedRoots">The normalized root folders.</param>
	/// <param name="normalizedFolder">The normalized folder to describe.</param>
	/// <param name="comparer">The comparer that decides whether the folder lies below a root.</param>
	/// <returns>
	/// The path below the first root that holds the folder, written with slashes, with the name of the root in front
	/// when there are several roots. A root itself is <see langword="null"/> when there is one root and its name
	/// when there are several. A folder that no root holds is its normalized path.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedRoots"/>, an entry of it, <paramref name="normalizedFolder"/>
	/// or <paramref name="comparer"/> is <see langword="null"/>.
	/// </exception>
	public static string? DescribeFolder(IReadOnlyList<string> normalizedRoots, string normalizedFolder, DocumentUriComparer comparer)
	{
		ArgumentNullException.ThrowIfNull(normalizedRoots);
		ArgumentNullException.ThrowIfNull(normalizedFolder);
		ArgumentNullException.ThrowIfNull(comparer);

		foreach (string root in normalizedRoots)
		{
			ArgumentNullException.ThrowIfNull(root, nameof(normalizedRoots));

			if (comparer.TryGetRelativePath(normalizedPath: normalizedFolder, normalizedDirectory: root, relativePath: out string below))
			{
				if (Path.DirectorySeparatorChar != '/')
					below = below.Replace(Path.DirectorySeparatorChar, '/');

				return DescribeBelow(normalizedRoots, root, below);
			}
		}

		return normalizedFolder;
	}

	// The description of a folder that a root holds: the name of the root leads when there are several roots, and the root itself has none
	// when it is the only one.
	private static string? DescribeBelow(IReadOnlyList<string> normalizedRoots, string root, string below)
	{
		if (normalizedRoots.Count > 1)
		{
			string rootName = Path.GetFileName(root);

			if (rootName.Length == 0)
				rootName = root;

			return below.Length == 0 ? rootName : $"{rootName}/{below}";
		}

		return below.Length == 0 ? null : below;
	}

	// Normalizes a path and reports paramName in the exceptions, so a list of roots names the caller's own parameter.
	private static string Normalize(string path, string paramName)
	{
		ArgumentNullException.ThrowIfNull(path, paramName);

		if (string.IsNullOrWhiteSpace(path))
			throw new ArgumentException("The path must not be empty.", paramName);

		if (!Path.IsPathFullyQualified(path))
			throw new ArgumentException("The path must be fully qualified.", paramName);

		string unifiedPath =
			Path.DirectorySeparatorChar == Path.AltDirectorySeparatorChar
				? path
				: path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);

		if (OperatingSystem.IsWindows())
			unifiedPath = StripExtendedLengthPrefixOnWindows(unifiedPath);

		string fullPath = Path.GetFullPath(unifiedPath);

		if (OperatingSystem.IsWindows())
			ThrowIfNotAFilePathOnWindows(fullPath);

		return Path.TrimEndingDirectorySeparator(fullPath);
	}

	// The extended-length forms of a drive or share path name the file that the standard form names, and the text of a file URI cannot carry
	// the prefix, so the prefix goes and both spellings are one path. GetFullPath leaves the dot segments of an extended path alone, so the
	// prefix goes before it runs. A volume form without a drive or share stays prefixed, and the check after GetFullPath rejects it.
	private static string StripExtendedLengthPrefixOnWindows(string path)
	{
		if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
			return @"\\" + path[8..];

		if (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length >= 6 && char.IsAsciiLetter(path[4]) && path[5] == ':')
			return path[4..];

		return path;
	}

	// GetFullPath resolves a reserved name such as c:\NUL to \\.\NUL, so the prefix tells a device from a file. The root holds the volume
	// identifier, so a colon after it separates a stream name. The NT spelling \??\ leaves GetFullPath unchanged and reaches the same volumes
	// and shares as the extended-length form, but the file URI of a path cannot carry it, so it is no file path.
	private static void ThrowIfNotAFilePathOnWindows(string fullPath)
	{
		if (fullPath.StartsWith(@"\??\", StringComparison.Ordinal))
			throw new NotSupportedException("The path is an NT path, which is not a file path.");

		if (fullPath.StartsWith(@"\\.\", StringComparison.Ordinal))
			throw new NotSupportedException("The path names a device, which is not a file path.");

		if (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal))
			throw new NotSupportedException("The path names a volume without a drive letter or a share, which is not a file path.");

		if (fullPath.AsSpan(Path.GetPathRoot(fullPath)?.Length ?? 0).Contains(':'))
			throw new NotSupportedException("The path contains a colon that is not part of a volume identifier.");
	}
}
