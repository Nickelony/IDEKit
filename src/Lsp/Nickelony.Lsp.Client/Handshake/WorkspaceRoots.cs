using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client;

/// <summary>The normalized workspace roots of one client, with the workspace folders advertised for them.</summary>
internal sealed class WorkspaceRoots
{
	private WorkspaceRoots(IReadOnlyList<string> paths, IReadOnlyList<WorkspaceFolder> folders)
	{
		Paths = paths;
		Folders = folders;
		DisplayText = string.Join(", ", paths);
	}

	/// <summary>The normalized root directory paths, in the caller's order.</summary>
	internal IReadOnlyList<string> Paths { get; }

	/// <summary>The workspace folders advertised to the server, one per root in the same order.</summary>
	internal IReadOnlyList<WorkspaceFolder> Folders { get; }

	/// <summary>The roots as one text for log messages.</summary>
	internal string DisplayText { get; }

	/// <summary>Normalizes the host's root directory paths and derives the workspace folders for them.</summary>
	/// <param name="workspaceRootDirectoryPaths">The host's root directories, or an empty list for a folderless session.</param>
	/// <param name="identity">The policy that decides whether two roots are duplicates, by the case rule of the volume that holds them.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="workspaceRootDirectoryPaths"/> contains a <see langword="null"/>, empty, whitespace-only, relative, or duplicate entry.
	/// </exception>
	/// <exception cref="NotSupportedException">A root uses a path form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">A root exceeds the host path-length limit.</exception>
	internal static WorkspaceRoots Create(IReadOnlyList<string> workspaceRootDirectoryPaths, DocumentIdentityPolicy identity)
	{
		// The list validates every entry and rejects an exact repeat; the policy then rejects the roots that one volume treats as one folder.
		string[] normalizedPaths =
		[
			.. LocalPath.NormalizeRoots(workspaceRootDirectoryPaths, LocalPathComparisonPolicy.CaseSensitive, nameof(workspaceRootDirectoryPaths)),
		];

		var folders = new WorkspaceFolder[normalizedPaths.Length];
		var seen = new HashSet<DocumentUri>(identity.Comparer);

		for (int i = 0; i < normalizedPaths.Length; i++)
		{
			if (!seen.Add(DocumentUri.FromLocalPath(normalizedPaths[i])))
				throw new ArgumentException($"The root folder list contains the duplicate path '{normalizedPaths[i]}'.", nameof(workspaceRootDirectoryPaths));

			folders[i] = new WorkspaceFolder(FileUriConversion.FromPath(normalizedPaths[i]), GetFolderName(normalizedPaths[i]));
		}

		return new WorkspaceRoots(Array.AsReadOnly(normalizedPaths), Array.AsReadOnly(folders));
	}

	/// <summary>Derives the workspace-folder display name from the normalized workspace root path.</summary>
	/// <param name="workspaceRootDirectoryPath">The normalized workspace root path.</param>
	/// <returns>The folder name to advertise to the language server.</returns>
	private static string GetFolderName(string workspaceRootDirectoryPath)
	{
		string trimmedWorkspaceRootDirectoryPath = workspaceRootDirectoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

		if (trimmedWorkspaceRootDirectoryPath.Length == 0)
			trimmedWorkspaceRootDirectoryPath = workspaceRootDirectoryPath;

		string folderName = Path.GetFileName(trimmedWorkspaceRootDirectoryPath);

		if (!string.IsNullOrEmpty(folderName))
			return folderName;

		// A filesystem root (for example "C:\" or "/") has no file name; report the root itself rather than its
		// drive or separator, so the advertised name is not the misleading "C:".
		string rootPath = Path.GetPathRoot(workspaceRootDirectoryPath) ?? string.Empty;

		if (!string.IsNullOrEmpty(rootPath))
			return rootPath;

		return workspaceRootDirectoryPath;
	}
}
