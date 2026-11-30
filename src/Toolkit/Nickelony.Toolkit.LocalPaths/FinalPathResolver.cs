namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Finds the path that a normalized path finally leads to, once every link on the way is followed.</summary>
/// <remarks>
/// <para>
/// On Windows the file system answers, through <see cref="FinalPathInterop"/>. Elsewhere the resolver walks the segments of the path and
/// reads the target of each link with the framework, the way <c>realpath</c> does: a link in the middle of the path is followed too,
/// not only the last segment, a link that the walk reaches again is a loop, and a target is read from the folder that holds the link.
/// </para>
/// <para>
/// A part that does not exist yet is appended to what the nearest existing part resolves to, because nothing below a missing part can
/// be a link. A link whose target does not exist is no missing part but a dangling link, and it has no final path.
/// </para>
/// </remarks>
internal static class FinalPathResolver
{
	// POSIX allows at least eight links on one path, and the common systems follow 40 before they report a loop.
	private const int MaxLinkFollowCount = 40;

	internal static bool TryResolve(string normalizedPath, out string finalPath) =>
		OperatingSystem.IsWindows() ? FinalPathInterop.TryResolve(normalizedPath, out finalPath) : TryResolveByLinks(normalizedPath, out finalPath);

	/// <summary>Resolves a normalized path by reading the links of the framework, segment by segment.</summary>
	/// <param name="normalizedPath">The normalized path.</param>
	/// <param name="finalPath">
	/// The final path, with no trailing separator unless it is a root, or an empty string when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when every link on the way was followed to an entry that exists;
	/// <see langword="false"/> for a dangling link, a loop, a target that cannot be read, or a target that is no fully qualified path.
	/// </returns>
	internal static bool TryResolveByLinks(string normalizedPath, out string finalPath) =>
		TryResolveByLinks(normalizedPath, ReadLinkTarget, Path.Exists, out finalPath);

	/// <summary>Resolves a normalized path, segment by segment, over the file system that the two functions describe.</summary>
	/// <param name="normalizedPath">The normalized path.</param>
	/// <param name="readLinkTarget">
	/// Reads the target of the link at a path, as the link spells it, and returns <see langword="null"/> for an entry that is no link
	/// and for one that does not exist. It throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for a link
	/// whose target cannot be read.
	/// </param>
	/// <param name="exists">Tells whether an entry that is no link exists.</param>
	/// <param name="finalPath">
	/// The final path, with no trailing separator unless it is a root, or an empty string when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when every link on the way was followed to an entry that exists;
	/// <see langword="false"/> for a dangling link, a loop, a target that cannot be read, or a target that is no fully qualified path.
	/// </returns>
	internal static bool TryResolveByLinks(
		string normalizedPath,
		Func<string, string?> readLinkTarget,
		Func<string, bool> exists,
		out string finalPath
	)
	{
		finalPath = string.Empty;

		string current = Path.GetPathRoot(normalizedPath) ?? string.Empty;

		if (current.Length == 0)
			return false;

		// The segments that are left, the next one on top. A segment that a link target brought is marked, because it must exist.
		var pending = new Stack<(string Name, bool FromLink)>();

		PushSegments(pending, normalizedPath[current.Length..], fromLink: false);

		int followCount = 0;
		bool missing = false;

		while (pending.Count > 0)
		{
			(string name, bool fromLink) = pending.Pop();

			if (name == ".")
				continue;

			if (name == "..")
			{
				current = Path.GetDirectoryName(current) ?? current;

				continue;
			}

			string next = Path.Join(current, name);

			if (missing)
			{
				current = next;

				continue;
			}

			string? target;

			try
			{
				target = readLinkTarget(next);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				return false;
			}

			if (target is null)
			{
				if (!exists(next))
				{
					// A name that a link brought and is not there is a dangling link, and a name of the path itself is a part to be created later.
					if (fromLink)
						return false;

					missing = true;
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
