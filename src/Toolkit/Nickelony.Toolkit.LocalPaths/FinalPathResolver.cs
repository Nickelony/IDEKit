using System.Text;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Finds the path that a path finally leads to, once every link on the way is followed.</summary>
/// <remarks>
/// <para>
/// On Windows the file system answers, through <see cref="FinalPathInterop"/>, and the path is normalized first, because Win32 collapses
/// the dot segments of a path as text before it reads the disk. Elsewhere the resolver walks the segments of the raw path and reads the
/// target of each link with the framework, the way <c>realpath</c> does: a link in the middle of the path is followed too, not only the
/// last segment, a <c>..</c> that follows a link leaves the place the link leads to and not the folder that holds the link, a link that
/// the walk reaches again is a loop, and a target is read from the folder that holds the link.
/// </para>
/// <para>
/// A part that does not exist yet is appended to what the nearest existing part resolves to, because nothing below a missing part can
/// be a link. A link whose target does not exist is no missing part but a dangling link, and it has no final path, and neither has a
/// part that the process may not examine, because a name that cannot be shown to be absent may be a link.
/// </para>
/// <para>
/// Resolving a path opens it, so a path on another machine makes the process connect there, and on Windows that connection can
/// authenticate. <see cref="TryPrepare"/> refuses the spellings that are no file (a pipe, the IPC share, a WebDAV host), and
/// <see cref="MayResolve"/> tells whether a path may be opened at all for a folder.
/// </para>
/// </remarks>
internal static class FinalPathResolver
{
	// POSIX allows at least eight links on one path, and the common systems follow 40 before they report a loop.
	private const int MaxLinkFollowCount = 40;

	// The shares that no file lives in: the pipe and mailslot namespaces, the inter-process share and the WebDAV redirector.
	private static readonly string[] s_refusedShares = ["pipe", "mailslot", "IPC$", "DavWWWRoot"];

	/// <summary>Turns a path into the form that the resolver reads, without touching the disk.</summary>
	/// <param name="path">The path.</param>
	/// <param name="preparedPath">The path to resolve, or an empty string when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="false"/> for a <see langword="null"/>, blank, relative or unnormalizable path, and for a Windows path that is no file:
	/// a pipe, the IPC share, or a WebDAV host.
	/// </returns>
	/// <remarks>
	/// Windows gets the normalized path, whose dot segments are collapsed as text, as Win32 would collapse them. A Unix-like system gets
	/// the path as written, with the separators it has, so a <c>..</c> after a link is read by the walk and not folded away first.
	/// </remarks>
	internal static bool TryPrepare(string? path, out string preparedPath)
	{
		preparedPath = string.Empty;

		if (OperatingSystem.IsWindows())
		{
			if (!LocalPath.TryNormalize(path, out string normalizedPath) || IsRefused(normalizedPath))
				return false;

			preparedPath = normalizedPath;

			return true;
		}

		if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
			return false;

		preparedPath = path;

		return true;
	}

	/// <summary>Resolves a prepared path.</summary>
	/// <param name="preparedPath">The path that <see cref="TryPrepare"/> returned.</param>
	/// <param name="finalPath">The final path, or an empty string when the method returns <see langword="false"/>.</param>
	/// <returns><see langword="true"/> when the final path was read.</returns>
	internal static bool TryResolve(string preparedPath, out string finalPath) =>
		OperatingSystem.IsWindows() ? FinalPathInterop.TryResolve(preparedPath, out finalPath) : TryResolveByLinks(preparedPath, out finalPath);

	/// <summary>Tells whether a path may be opened to resolve it, for a folder that holds the path or leads to it.</summary>
	/// <param name="preparedPath">The prepared path to open.</param>
	/// <param name="preparedFolder">The prepared folder, as the caller wrote it.</param>
	/// <param name="finalFolder">The final path of the folder.</param>
	/// <returns>
	/// <see langword="true"/> when the path is on the volume that the folder is written on or leads to: the same drive, or the same server and
	/// share. Always <see langword="true"/> off Windows, which has one root.
	/// </returns>
	/// <remarks>
	/// Opening a path on another machine connects there, so a path on a volume that the folder does not name is never opened: it counts
	/// as outside without a call, even when a junction on that volume leads into the folder.
	/// </remarks>
	internal static bool MayResolve(string preparedPath, string preparedFolder, string finalFolder)
	{
		if (!OperatingSystem.IsWindows())
			return true;

		string designator = GetVolumeDesignator(preparedPath);

		return string.Equals(designator, GetVolumeDesignator(preparedFolder), StringComparison.OrdinalIgnoreCase)
			|| string.Equals(designator, GetVolumeDesignator(finalFolder), StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Gets the drive (<c>C:</c>) or the server and share (<c>\\server\share</c>) that a normalized Windows path starts with.</summary>
	/// <param name="normalizedPath">The normalized path, written with backslashes.</param>
	/// <returns>The designator, which is empty for a path that has none.</returns>
	internal static string GetVolumeDesignator(string normalizedPath)
	{
		if (normalizedPath.StartsWith(@"\\", StringComparison.Ordinal))
		{
			// Empty segments stay, so \\\srv\share names the server "" and never matches \\srv\share.
			string[] parts = normalizedPath[2..].Split('\\', 3);

			return parts.Length >= 2 ? $@"\\{parts[0]}\{parts[1]}" : $@"\\{parts[0]}";
		}

		return normalizedPath.Length >= 2 && normalizedPath[1] == ':' ? normalizedPath[..2] : string.Empty;
	}

	/// <summary>Tells whether a normalized Windows path names something that is no file, so opening it would connect to a service.</summary>
	/// <param name="normalizedPath">The normalized path, written with backslashes.</param>
	/// <returns>
	/// <see langword="true"/> for a path on a share of the pipe, the mailslot or the IPC namespace, for the WebDAV redirector, and for a host
	/// written with an <c>@</c>, which is how WebDAV names a port or TLS (<c>host@SSL</c>, <c>host@8080</c>), and for a UNC path whose server
	/// or share is empty or missing, such as <c>\\\srv\share</c>, which no file lives on either.
	/// </returns>
	internal static bool IsRefused(string normalizedPath)
	{
		if (!normalizedPath.StartsWith(@"\\", StringComparison.Ordinal))
			return false;

		string[] parts = normalizedPath[2..].Split('\\', 3);

		if (parts[0].Length == 0 || parts[0].Contains('@'))
			return true;

		if (parts.Length < 2 || parts[1].Length == 0)
			return true;

		return s_refusedShares.Contains(parts[1], StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>Resolves a path by reading the links of the framework, segment by segment.</summary>
	/// <param name="path">The fully qualified path, which may hold dot segments and repeated separators.</param>
	/// <param name="finalPath">
	/// The final path, with no trailing separator unless it is a root, or an empty string when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when every link on the way was followed to an entry that exists;
	/// <see langword="false"/> for a dangling link, a loop, a part that cannot be examined, or a target that is no fully qualified path.
	/// </returns>
	internal static bool TryResolveByLinks(string path, out string finalPath) =>
		TryResolveByLinks(path, ReadLinkTarget, Path.Exists, IsAbsent, out finalPath);

	/// <summary>Resolves a path, segment by segment, over the file system that the three functions describe.</summary>
	/// <param name="path">The fully qualified path, which may hold dot segments and repeated separators.</param>
	/// <param name="readLinkTarget">
	/// Reads the target of the link at a path, as the link spells it. It returns <see langword="null"/> for an entry that is no link and
	/// for one that does not exist, and for one that cannot be examined too, because the framework of a Unix-like system answers
	/// <see langword="null"/> for every error. It throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for a
	/// link whose target is known to exist and cannot be read.
	/// </param>
	/// <param name="exists">Tells whether an entry that is no link exists.</param>
	/// <param name="isAbsent">
	/// Tells whether a name that is not a link and does not exist is shown to be absent: its folder could be searched and holds no such
	/// name. It answers <see langword="false"/> when the folder cannot be searched or the check fails, because the name may be a link that
	/// the process may not read.
	/// </param>
	/// <param name="finalPath">
	/// The final path, with no trailing separator unless it is a root, or an empty string when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when every link on the way was followed to an entry that exists;
	/// <see langword="false"/> for a dangling link, a loop, a part that cannot be examined, or a target that is no fully qualified path.
	/// </returns>
	internal static bool TryResolveByLinks(
		string path,
		Func<string, string?> readLinkTarget,
		Func<string, bool> exists,
		Func<string, bool> isAbsent,
		out string finalPath
	)
	{
		finalPath = string.Empty;

		string current = Path.GetPathRoot(path) ?? string.Empty;

		if (current.Length == 0)
			return false;

		// The segments that are left, the next one on top. A segment that a link target brought is marked, because it must exist.
		var pending = new Stack<(string Name, bool FromLink)>();

		PushSegments(pending, path[current.Length..], fromLink: false);

		int followCount = 0;

		// The count of names of the path itself that are not there yet and that the walk stands on, so a ".." that leaves them reads links again.
		int missingCount = 0;

		while (pending.Count > 0)
		{
			(string name, bool fromLink) = pending.Pop();

			if (name == ".")
				continue;

			if (name == "..")
			{
				current = Path.GetDirectoryName(current) ?? current;

				if (missingCount > 0)
					missingCount--;

				continue;
			}

			string next = Path.Join(current, name);

			if (missingCount > 0)
			{
				current = next;
				missingCount++;

				continue;
			}

			string? target;

			try
			{
				target = readLinkTarget(next);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
			{
				return false;
			}

			if (target is null)
			{
				if (!exists(next))
				{
					// A name that a link brought and is not there is a dangling link, and a name of the path itself is a part to be created later,
					// when it is shown to be absent.
					if (fromLink || !isAbsent(next))
						return false;

					missingCount = 1;
				}

				current = next;

				continue;
			}

			if (++followCount > MaxLinkFollowCount)
				return false;

			string targetRoot = Path.GetPathRoot(target) ?? string.Empty;

			if (targetRoot.Length > 0)
			{
				if (!Path.IsPathFullyQualified(target))
					return false;

				current = targetRoot;
			}

			PushSegments(pending, target[targetRoot.Length..], fromLink: true);
		}

		finalPath = Path.TrimEndingDirectorySeparator(current);

		return true;
	}

	/// <summary>Tells whether a name that no entry answers to is shown to be absent from its folder.</summary>
	/// <param name="path">The path of the name.</param>
	/// <returns>
	/// <see langword="true"/> when the folder could be listed and holds no such name, or is no folder; <see langword="false"/> when it
	/// cannot be listed, which includes a folder that the process may not search, or when it holds the name after all.
	/// </returns>
	/// <remarks>
	/// The framework of a Unix-like system reads an entry in a folder that the process may not search as a name that is not there, so
	/// a link inside such a folder would pass for a missing part. Listing the folder tells the two apart.
	/// </remarks>
	internal static bool IsAbsent(string path)
	{
		string? folder = Path.GetDirectoryName(path);

		if (folder is null)
			return false;

		string name = Path.GetFileName(path);

		try
		{
			var options = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };

			// The listing costs one pass over the folder for each name that is checked, which happens once for each path that resolves
			// through a missing part. A name that matches an entry in any way counts as present, so the check fails closed on a volume that
			// folds case or Unicode form in a way the platform rule does not know.
			string folded = name.Normalize(NormalizationForm.FormC);

			foreach (string entry in Directory.EnumerateFileSystemEntries(folder, "*", options))
			{
				if (MatchesName(Path.GetFileName(entry), folded))
					return false;
			}

			return true;
		}
		catch (DirectoryNotFoundException)
		{
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			// A folder that is a file has no names to list, and nothing is below a file.
			return File.Exists(folder);
		}
	}

	// A name matches when it is the same name ordinally, ignoring case, or in Unicode form C. A name that cannot be normalized matches, so a
	// name that cannot be compared is never read as absent.
	private static bool MatchesName(string entryName, string foldedName)
	{
		try
		{
			return string.Equals(entryName.Normalize(NormalizationForm.FormC), foldedName, StringComparison.OrdinalIgnoreCase);
		}
		catch (ArgumentException)
		{
			return true;
		}
	}

	// A Unix-like system reads the link itself, whatever the entry is and even when its target is missing, so one call answers.
	//
	// Windows needs to know whether the entry is a folder to open it, and an entry that carries no reparse-point attribute is no link and
	// costs no further call. The attributes are those of the entry itself, so a link whose target is missing still has them, and a name
	// that is not there has none.
	private static string? ReadLinkTarget(string path)
	{
		if (!OperatingSystem.IsWindows())
			return new FileInfo(path).LinkTarget;

		FileAttributes attributes;

		try
		{
			attributes = File.GetAttributes(path);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return null;
		}

		if ((attributes & FileAttributes.ReparsePoint) == 0)
			return null;

		FileSystemInfo info = (attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(path) : new FileInfo(path);

		return info.LinkTarget;
	}

	private static void PushSegments(Stack<(string Name, bool FromLink)> pending, string path, bool fromLink)
	{
		string[] names = path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

		for (int i = names.Length - 1; i >= 0; i--)
			pending.Push((names[i], fromLink));
	}
}
