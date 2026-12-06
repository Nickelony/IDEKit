using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Normalizes local file-system paths into the one spelling used as its identity, compares them, and finds where a path
/// finally leads through links.
/// </summary>
/// <remarks>
/// <para>
/// A path is normalized for identity, so it must be fully qualified: a relative path
/// would resolve against the process's current directory and bind the path's identity to ambient process state.
/// A normalized path is a full path with unified separators and no trailing separator. It preserves the input
/// casing and is not Unicode-normalized, so it is a display and protocol value rather than a case-insensitive key:
/// compare normalized paths with the <see cref="LocalPathComparisonPolicy"/> of the host.
/// </para>
/// <para>
/// Only <see cref="TryGetFinalPath"/> and the two <c>IsFolderOrDescendantThroughLinks</c> members read the disk; every
/// other member works on text.
/// </para>
/// </remarks>
public static class LocalPath
{
	/// <summary>Normalizes a fully qualified local path.</summary>
	/// <param name="path">The fully qualified path to normalize.</param>
	/// <returns>The normalized path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="path"/> is one of the following:
	/// <list type="bullet">
	/// <item><description>Empty or whitespace-only.</description></item>
	/// <item><description>Relative.</description></item>
	/// <item><description>Invalid on the current platform.</description></item>
	/// </list>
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
	/// <param name="rootFolderPaths">The root folders to normalize.</param>
	/// <param name="identityPolicy">
	/// The policy that decides which roots are duplicates, by the case rule of the volume that holds each root.
	/// </param>
	/// <param name="rootFolderPathsExpression">
	/// The argument expression of <paramref name="rootFolderPaths"/>, which the compiler supplies and the exceptions
	/// report as the parameter name, so a constructor that forwards its own parameter reports that parameter.
	/// A caller omits it.
	/// </param>
	/// <returns>The normalized root paths in caller order, which preserve the caller's casing.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPaths"/> or <paramref name="identityPolicy"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rootFolderPaths"/> contains one of the following, where duplicates follow
	/// <paramref name="identityPolicy"/>:
	/// <list type="bullet">
	/// <item><description><see langword="null"/>, empty or whitespace-only.</description></item>
	/// <item><description>Relative.</description></item>
	/// <item><description>A duplicate of another entry.</description></item>
	/// </list>
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// An entry names a stream or a device on Windows, as <see cref="Normalize(string)"/> rejects.
	/// </exception>
	/// <remarks>
	/// Two roots that differ only by case are one folder on a volume that the policy declares case-insensitive and two
	/// folders on a volume that it declares case-sensitive. An empty list is valid and names no root folder.
	/// </remarks>
	public static IReadOnlyList<string> NormalizeRoots(
		IReadOnlyList<string> rootFolderPaths,
		DocumentIdentityPolicy identityPolicy,
		[CallerArgumentExpression(nameof(rootFolderPaths))] string? rootFolderPathsExpression = null
	)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPaths, rootFolderPathsExpression ?? nameof(rootFolderPaths));
		ArgumentNullException.ThrowIfNull(identityPolicy);

		string paramName = rootFolderPathsExpression ?? nameof(rootFolderPaths);

		string[] normalizedRootFolderPaths = new string[rootFolderPaths.Count];
		var seenRootFolderPaths = new HashSet<DocumentUri>(identityPolicy.Comparer);

		for (int i = 0; i < rootFolderPaths.Count; i++)
		{
			string rootFolderPath = rootFolderPaths[i];

			if (string.IsNullOrWhiteSpace(rootFolderPath))
				throw new ArgumentException("Root folder paths must not be null, empty, or whitespace-only.", paramName);

			if (!Path.IsPathFullyQualified(rootFolderPath))
				throw new ArgumentException($"The root folder path '{rootFolderPath}' must be fully qualified.", paramName);

			string normalizedRootFolderPath = Normalize(rootFolderPath, paramName);

			if (!seenRootFolderPaths.Add(DocumentUri.FromLocalPath(normalizedRootFolderPath)))
				throw new ArgumentException($"The root folder list contains the duplicate path '{normalizedRootFolderPath}'.", paramName);

			normalizedRootFolderPaths[i] = normalizedRootFolderPath;
		}

		return normalizedRootFolderPaths;
	}

	/// <summary>Determines whether a normalized path is a folder itself or lies beneath it.</summary>
	/// <param name="normalizedPath">The normalized path to test.</param>
	/// <param name="normalizedFolder">
	/// The normalized folder, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="pathComparison">The policy that decides whether two spellings name one location.</param>
	/// <returns>
	/// <see langword="true"/> when the path equals the folder or continues
	/// it past a directory separator; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedFolder"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A sibling that shares a name prefix with the folder is not beneath it. Both arguments must be normalized:
	/// a path that spells a separator with the alternate character, where the platform has one, does not continue
	/// the folder.
	/// </para>
	/// <para>
	/// The policy applies one case rule to the whole path. A host whose folders lie on volumes with different rules
	/// uses <see cref="DocumentUriComparer.IsFolderOrDescendant"/>, which applies the rule of the volume
	/// that holds each part.
	/// </para>
	/// </remarks>
	public static bool IsFolderOrDescendant(string normalizedPath, string normalizedFolder, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		if (!normalizedPath.StartsWith(normalizedFolder, pathComparison.Comparison))
			return false;

		// A drive root already ends with a separator, and any other folder, a share root included, needs a separator right after it
		// so a sibling that shares its name prefix cannot match.
		return normalizedPath.Length == normalizedFolder.Length
			|| Path.EndsInDirectorySeparator(normalizedFolder)
			|| normalizedPath[normalizedFolder.Length] == Path.DirectorySeparatorChar;
	}

	/// <summary>Finds the path that a path finally leads to, once every link on the way is followed.</summary>
	/// <param name="path">The fully qualified path, which need not exist.</param>
	/// <param name="finalPath">
	/// The final path when the method returns <see langword="true"/>; otherwise, an empty string.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the final path could be read; <see langword="false"/> for a <see langword="null"/>,
	/// blank, relative or unnormalizable path, for a Windows path that is no file (a pipe, the IPC share, a WebDAV
	/// host), and for a path whose links cannot be followed to an end.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A symbolic link, a junction or a mount point anywhere on the way changes where a path leads, so the text of a
	/// path says nothing about the file it reaches. The nearest existing part of the path is resolved by the operating
	/// system, and the parts that do not exist yet are appended to the result, so a file about to be created has a
	/// final path too. On Windows the file system answers for every kind of link, an extended-length or UNC path
	/// included. On Linux and macOS every link of the path is followed segment by segment, as <c>realpath</c> does,
	/// and a <c>..</c> after a link leaves the place the link leads to.
	/// </para>
	/// <para>
	/// The method opens the path, so a path on another machine makes the process connect to it, and on Windows that
	/// connection can authenticate with the credentials of the user. It blocks on the file system, takes no
	/// cancellation token and can wait for the timeout of the network on a share that is offline. It keeps no state
	/// and may be called from any thread. A caller that checks a path it does not trust should use
	/// <see cref="IsFolderOrDescendantThroughLinks(string, string, LocalPathComparisonPolicy)"/>, which on Windows never
	/// opens a path that is spelled on another volume, server or share than the folder's. A symbolic link on the volume
	/// of the folder that points to a share is followed by the open, so the call can contact that server too; creating
	/// such a link needs the right to create symbolic links.
	/// </para>
	/// <para>
	/// Whatever cannot be resolved has no final path, and a caller that guards a folder treats it as outside: a dangling
	/// link, a loop of links, a part that the process may not open, and a missing drive or share. The result is the
	/// answer of one moment, so a link that another process swaps between this call and the open of the file is outside
	/// what it claims, and so are a hard link and a bind mount of Linux, which are no links that the call can see.
	/// A caller that opens the file opens <paramref name="finalPath"/>, and not its own text of the path. On Windows the
	/// normalized path names the same file; on Linux and macOS it does not when a <c>..</c> follows a link.
	/// </para>
	/// <para>
	/// The final path is normalized, except that a volume with no drive letter, such as one that is mounted at a folder,
	/// keeps the <c>\\?\Volume{...}</c> form, which <see cref="Normalize(string)"/> refuses, and that a mapped or
	/// <c>subst</c> drive comes back as the share or the folder it stands for. An existing part is spelled as the disk
	/// spells it on Windows, so compare final paths with a <see cref="LocalPathComparisonPolicy"/> and never with
	/// <c>==</c>.
	/// </para>
	/// </remarks>
	public static bool TryGetFinalPath(string? path, out string finalPath)
	{
		finalPath = string.Empty;

		return FinalPathResolver.TryPrepare(path, out string preparedPath) && FinalPathResolver.TryResolve(preparedPath, out finalPath);
	}

	/// <summary>
	/// Determines whether the final path of a path is the final path of a folder or lies beneath it.
	/// </summary>
	/// <param name="path">The fully qualified path to test, which need not exist.</param>
	/// <param name="folder">The fully qualified folder.</param>
	/// <param name="pathComparison">The policy that decides whether two spellings name one location.</param>
	/// <returns>
	/// <see langword="true"/> when the final path of the path equals the final path of the folder or continues it past a
	/// directory separator; <see langword="false"/> when it leads elsewhere, when either final path cannot be read, and
	/// when the path or the folder is relative or blank.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="folder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <see cref="IsFolderOrDescendant"/> compares text, so a path inside a folder reaches whatever a link inside the
	/// folder points to. This test resolves both with <see cref="TryGetFinalPath"/>, so a link inside the folder that
	/// leads out of it fails the test, and a folder that is itself a link still holds its files. The test stops the links
	/// that arrive with the content of a folder, such as those of a project in an archive. A process that swaps a link
	/// between the test and the open of the file, a hard link and a bind mount of Linux are outside what it claims, and a
	/// volume that is mounted at a folder below the root counts as outside, because its final path names the volume.
	/// A caller that opens the file opens the final path that <see cref="TryGetFinalPath"/> returns, and not its own
	/// text of the path. On Windows the normalized path names the same file; on Linux and macOS it does not when a
	/// <c>..</c> follows a link, because the test reads the path as written.
	/// </para>
	/// <para>
	/// On Windows the folder is resolved first, and the path is opened only when it is spelled on the volume that the
	/// folder is written on or leads to: the same drive, or the same server and share. A path spelled on another volume
	/// is outside without a call, so a path such as <c>\\attacker\share\x</c> is never opened, and a path that reaches
	/// the folder through a junction on another drive counts as outside. A pipe, the IPC share and a WebDAV host are
	/// always outside, as is a path with an empty server or share. A symbolic link on the volume of the folder that
	/// points to a share is followed by the open, so the test can contact that server; creating such a link needs the
	/// right to create symbolic links. Other platforms have one root, so nothing is refused by volume: on macOS
	/// <c>/net/host</c> and on Linux an autofs mount contact a host when they are opened, and the test does not refuse
	/// them.
	/// </para>
	/// <para>
	/// The method blocks on the file system, takes no cancellation token and can wait for the timeout of the network on a
	/// folder that is on an offline share. It keeps no state and may be called from any thread. Each call resolves the
	/// folder again, so a caller that tests many paths against one folder resolves the folder once with
	/// <see cref="TryGetFinalPath"/> and calls <see cref="IsFolderOrDescendant"/> on the final paths.
	/// </para>
	/// </remarks>
	public static bool IsFolderOrDescendantThroughLinks(string path, string folder, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(folder);

		return IsInsideThroughLinks(path, folder, (finalPath, finalFolder) => IsFolderOrDescendant(finalPath, finalFolder, pathComparison));
	}

	/// <summary>
	/// Determines whether the final path of a path is the final path of a folder or lies beneath it, by the case rule of
	/// the volume that holds each part.
	/// </summary>
	/// <param name="path">The fully qualified path to test, which need not exist.</param>
	/// <param name="folder">The fully qualified folder.</param>
	/// <param name="comparer">The comparer that decides whether the final path lies beneath the folder.</param>
	/// <returns>
	/// <see langword="true"/> when the final path of the path equals the final path of the folder or continues it past a
	/// directory separator; <see langword="false"/> when it leads elsewhere, when either final path cannot be read, and
	/// when the path or the folder is relative or blank.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="path"/>, <paramref name="folder"/> or <paramref name="comparer"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The same test as <see cref="IsFolderOrDescendantThroughLinks(string, string, LocalPathComparisonPolicy)"/>, with the
	/// case rule read from the volume of each part. The comparer reads the spelling of the final paths, so a volume that
	/// the policy declares by the spelling of a link or of a <c>subst</c> drive does not apply to a path that is reached
	/// through it, and a host declares the volume by the spelling of its target.
	/// </remarks>
	public static bool IsFolderOrDescendantThroughLinks(string path, string folder, DocumentUriComparer comparer)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(folder);
		ArgumentNullException.ThrowIfNull(comparer);

		return IsInsideThroughLinks(path, folder, comparer.IsFolderOrDescendant);
	}

	/// <summary>
	/// Returns the part of a normalized path below a normalized folder, written with the separators of the platform.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to measure.</param>
	/// <param name="normalizedFolder">
	/// The normalized folder, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="pathComparison">The policy that decides whether two spellings name one location.</param>
	/// <param name="relativePath">
	/// The path below the folder, which is empty when the path is the folder itself and when the method
	/// returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the folder
	/// or lies beneath it, as <see cref="IsFolderOrDescendant"/> decides; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedFolder"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The policy decides which paths lie beneath the folder,
	/// whereas <see cref="Path.GetRelativePath(string, string)"/> compares ordinally on a Unix-like system and walks
	/// up with <c>..</c> instead of reporting a path outside. The remainder keeps the casing of the path.
	/// </para>
	/// <para>
	/// The policy applies one case rule to the whole path. A host whose folders lie on volumes with different rules
	/// uses <see cref="DocumentUriComparer.TryGetRelativePath"/>, which applies the rule of the volume
	/// that holds each part.
	/// </para>
	/// </remarks>
	public static bool TryGetRelativePath(
		string normalizedPath,
		string normalizedFolder,
		LocalPathComparisonPolicy pathComparison,
		out string relativePath
	)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		relativePath = string.Empty;

		if (!IsFolderOrDescendant(normalizedPath, normalizedFolder, pathComparison))
			return false;

		if (normalizedPath.Length > normalizedFolder.Length)
		{
			int start = Path.EndsInDirectorySeparator(normalizedFolder) ? normalizedFolder.Length : normalizedFolder.Length + 1;
			relativePath = normalizedPath[start..];
		}

		return true;
	}

	/// <summary>
	/// Returns the part of a normalized path below a normalized folder, written with slashes on every platform.
	/// </summary>
	/// <param name="normalizedPath">The normalized path to measure.</param>
	/// <param name="normalizedFolder">
	/// The normalized folder, which ends in a separator only when it is a drive root.
	/// </param>
	/// <param name="pathComparison">The policy that decides whether two spellings name one location.</param>
	/// <param name="relativePath">
	/// The path below the folder, which is empty when the path is the folder itself and when the method
	/// returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the path equals the folder or lies beneath it; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/> or <paramref name="normalizedFolder"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The slash form suits a key or a glob that must read the same on every platform. Only the directory separator
	/// turns into a slash, so on a Unix-like system a backslash stays part of a file name.
	/// </remarks>
	public static bool TryGetRelativePathWithSlashes(
		string normalizedPath,
		string normalizedFolder,
		LocalPathComparisonPolicy pathComparison,
		out string relativePath
	)
	{
		bool isBelow = TryGetRelativePath(normalizedPath, normalizedFolder, pathComparison, out relativePath);

		if (Path.DirectorySeparatorChar != '/')
			relativePath = relativePath.Replace(Path.DirectorySeparatorChar, '/');

		return isBelow;
	}

	/// <summary>Moves a normalized path from one folder onto another, keeping the part below the folder.</summary>
	/// <param name="normalizedPath">The normalized path to move, which is the source folder or lies beneath it.</param>
	/// <param name="normalizedSourceFolder">The normalized folder that the path lies beneath.</param>
	/// <param name="destinationFolder">The folder that takes its place, which is used as given.</param>
	/// <param name="pathComparison">The policy that decides whether the path lies beneath the source folder.</param>
	/// <returns>The destination folder joined with the part of the path below the source folder.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedPath"/>, <paramref name="normalizedSourceFolder"/> or <paramref name="destinationFolder"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="normalizedPath"/> is neither <paramref name="normalizedSourceFolder"/> nor beneath it.
	/// </exception>
	public static string Rebase(string normalizedPath, string normalizedSourceFolder, string destinationFolder, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(normalizedPath);
		ArgumentNullException.ThrowIfNull(normalizedSourceFolder);
		ArgumentNullException.ThrowIfNull(destinationFolder);

		if (!TryGetRelativePath(normalizedPath, normalizedFolder: normalizedSourceFolder, pathComparison, out string relativePath))
			throw new ArgumentException($"The path '{normalizedPath}' is neither '{normalizedSourceFolder}' nor beneath it.", nameof(normalizedPath));

		return Path.Combine(destinationFolder, relativePath);
	}

	/// <summary>
	/// Describes a folder by its path below the root folder that holds it, for a list that shows where a file lives.
	/// </summary>
	/// <param name="normalizedRootFolderPaths">The normalized root folders.</param>
	/// <param name="normalizedFolder">The normalized folder to describe.</param>
	/// <param name="pathComparison">The policy that decides whether two spellings name one location.</param>
	/// <returns>
	/// The path below the first root that holds the folder, in slashes, with the root's name in front
	/// when there are several roots. A root itself is <see langword="null"/> for one root, and its name for several.
	/// A folder that no root holds is its normalized path.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedRootFolderPaths"/>, an entry of it or <paramref name="normalizedFolder"/>
	/// is <see langword="null"/>.
	/// </exception>
	public static string? DescribeFolder(IReadOnlyList<string> normalizedRootFolderPaths, string normalizedFolder, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(normalizedRootFolderPaths);
		ArgumentNullException.ThrowIfNull(normalizedFolder);

		foreach (string rootFolderPath in normalizedRootFolderPaths)
		{
			ArgumentNullException.ThrowIfNull(rootFolderPath, nameof(normalizedRootFolderPaths));

			if (TryGetRelativePathWithSlashes(normalizedPath: normalizedFolder, normalizedFolder: rootFolderPath, pathComparison, relativePath: out string below))
				return DescribeBelow(normalizedRootFolderPaths, rootFolderPath, below);
		}

		return normalizedFolder;
	}

	/// <summary>
	/// Describes a folder by its path below the root folder that holds it, reading each folder name by the rule
	/// of the volume that holds it.
	/// </summary>
	/// <param name="normalizedRootFolderPaths">The normalized root folders.</param>
	/// <param name="normalizedFolder">The normalized folder to describe.</param>
	/// <param name="comparer">The comparer that decides whether the folder lies below a root.</param>
	/// <returns>
	/// The path below the first root that holds the folder, in slashes, with the root's name in front
	/// when there are several roots. A root itself is <see langword="null"/> for one root, and its name for several.
	/// A folder that no root holds is its normalized path.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="normalizedRootFolderPaths"/>, an entry of it, <paramref name="normalizedFolder"/>
	/// or <paramref name="comparer"/> is <see langword="null"/>.
	/// </exception>
	public static string? DescribeFolder(IReadOnlyList<string> normalizedRootFolderPaths, string normalizedFolder, DocumentUriComparer comparer)
	{
		ArgumentNullException.ThrowIfNull(normalizedRootFolderPaths);
		ArgumentNullException.ThrowIfNull(normalizedFolder);
		ArgumentNullException.ThrowIfNull(comparer);

		foreach (string rootFolderPath in normalizedRootFolderPaths)
		{
			ArgumentNullException.ThrowIfNull(rootFolderPath, nameof(normalizedRootFolderPaths));

			if (comparer.TryGetRelativePath(normalizedPath: normalizedFolder, normalizedFolder: rootFolderPath, relativePath: out string below))
			{
				if (Path.DirectorySeparatorChar != '/')
					below = below.Replace(Path.DirectorySeparatorChar, '/');

				return DescribeBelow(normalizedRootFolderPaths, rootFolderPath, below);
			}
		}

		return normalizedFolder;
	}

	// Resolves the folder first and opens the path only when it is on the volume of the folder, so a path on another machine is outside
	// without a connection to it. A final path that cannot be read, on either side, is outside.
	private static bool IsInsideThroughLinks(string path, string folder, Func<string, string, bool> isBeneath)
	{
		if (
			!FinalPathResolver.TryPrepare(folder, out string preparedFolder)
			|| !FinalPathResolver.TryResolve(preparedFolder, out string finalFolder)
			|| !FinalPathResolver.TryPrepare(path, out string preparedPath)
			|| !FinalPathResolver.MayResolve(preparedPath, preparedFolder, finalFolder)
			|| !FinalPathResolver.TryResolve(preparedPath, out string finalPath)
		)
		{
			return false;
		}

		return isBeneath(finalPath, finalFolder);
	}

	// The description of a folder that a root holds: the name of the root leads when there are several roots, and the root itself has none
	// when it is the only one.
	private static string? DescribeBelow(IReadOnlyList<string> normalizedRootFolderPaths, string rootFolderPath, string below)
	{
		if (normalizedRootFolderPaths.Count > 1)
		{
			string rootName = Path.GetFileName(rootFolderPath);

			if (rootName.Length == 0)
				rootName = rootFolderPath;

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
	// the prefix, so the prefix goes and both spellings are one path.
	//
	// GetFullPath leaves the dot segments of an extended path alone, so the prefix goes before it runs. A volume form without a drive or
	// share stays prefixed, and the check after GetFullPath rejects it.
	private static string StripExtendedLengthPrefixOnWindows(string path)
	{
		if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
			return @"\\" + path[8..];

		if (path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.Length >= 6 && char.IsAsciiLetter(path[4]) && path[5] == ':')
			return path[4..];

		return path;
	}

	// GetFullPath resolves a reserved name such as c:\NUL to \\.\NUL, so the prefix tells a device from a file. The root holds the volume
	// identifier, so a colon after it separates a stream name.
	//
	// The NT spelling \??\ leaves GetFullPath unchanged and reaches the same volumes and shares as the extended-length form, but the
	// file URI of a path cannot carry it, so it is no file path.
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
