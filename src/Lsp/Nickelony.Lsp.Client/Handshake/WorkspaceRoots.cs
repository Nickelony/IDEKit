using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client;

/// <summary>
/// The normalized workspace roots of one client as a versioned set, with the workspace folders advertised for them.
/// </summary>
/// <remarks>
/// <para>
/// The client, its handshake and its RPC target read the set as it stands when they need it, so a restart
/// starts the next session with the roots as they are then. Each change replaces the immutable snapshot under one lock
/// and bumps its version, so a reader never sees a path list beside the folder list of another version.
/// </para>
/// <para>
/// <see cref="ChangeGate"/> orders the changes against the notifications they cause, because the order
/// in which the server learns of two changes must be the order in which they applied.
/// </para>
/// </remarks>
internal sealed class WorkspaceRoots
{
	private readonly DocumentIdentityPolicy _identityPolicy;
	private readonly Func<string, string>? _getFolderName;
	private readonly object _syncRoot = new();

	private WorkspaceFoldersSnapshot _snapshot;

	private WorkspaceRoots(DocumentIdentityPolicy identityPolicy, WorkspaceFoldersSnapshot snapshot, Func<string, string>? getFolderName)
	{
		_identityPolicy = identityPolicy;
		_snapshot = snapshot;
		_getFolderName = getFolderName;
	}

	/// <summary>Admits one change and its notification at a time, in the order the changes apply.</summary>
	internal SemaphoreSlim ChangeGate { get; } = new(1, 1);

	/// <summary>The roots as they stand now.</summary>
	internal WorkspaceFoldersSnapshot Snapshot => Volatile.Read(ref _snapshot);

	/// <summary>The normalized root folder paths, in the order the roots joined.</summary>
	internal IReadOnlyList<string> Paths => Snapshot.RootFolderPaths;

	/// <summary>The workspace folders advertised to the server, one per root in the same order.</summary>
	internal IReadOnlyList<WorkspaceFolder> Folders => Snapshot.Folders;

	/// <summary>The roots as one text for log messages.</summary>
	internal string WorkspaceRootFolderPathsDisplayText => string.Join(", ", Snapshot.RootFolderPaths);

	/// <summary>Normalizes the host's root folder paths and derives the workspace folders for them.</summary>
	/// <param name="workspaceRootFolderPaths">
	/// The host's root folders, or an empty list for a folderless session.
	/// </param>
	/// <param name="identityPolicy">
	/// The policy that decides whether two roots are duplicates, by the case rule of the volume that holds them.
	/// </param>
	/// <param name="getFolderName">
	/// Names the folder of a root, or <see langword="null"/> to name it after the last segment of its path.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="workspaceRootFolderPaths"/> contains a <see langword="null"/>, empty, whitespace-only, relative,
	/// or duplicate entry.
	/// </exception>
	/// <exception cref="NotSupportedException">A root uses a path form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">A root exceeds the host path-length limit.</exception>
	internal static WorkspaceRoots Create(
		IReadOnlyList<string> workspaceRootFolderPaths,
		DocumentIdentityPolicy identityPolicy,
		Func<string, string>? getFolderName = null
	)
	{
		string[] normalizedPaths = [.. LocalPath.NormalizeRoots(workspaceRootFolderPaths, identityPolicy, nameof(workspaceRootFolderPaths))];

		var folders = new WorkspaceFolder[normalizedPaths.Length];

		for (int i = 0; i < normalizedPaths.Length; i++)
			folders[i] = CreateFolder(normalizedPaths[i], getFolderName);

		return new WorkspaceRoots(
			identityPolicy,
			new WorkspaceFoldersSnapshot(Version: 0, Array.AsReadOnly(normalizedPaths), Array.AsReadOnly(folders)),
			getFolderName
		);
	}

	/// <summary>Adds a root unless the set already holds it.</summary>
	/// <param name="folderPath">The root folder to add.</param>
	/// <returns>The change that was applied, or <see langword="null"/> when the set already held the root.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="NotSupportedException">The path uses a form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">The path exceeds the host path-length limit.</exception>
	internal WorkspaceFoldersChangedEventArgs? Add(string folderPath)
	{
		string normalizedPath = LocalPath.NormalizeRoots([folderPath], _identityPolicy, nameof(folderPath))[0];

		lock (_syncRoot)
		{
			WorkspaceFoldersSnapshot before = _snapshot;

			if (IndexOf(before.RootFolderPaths, normalizedPath) >= 0)
				return null;

			WorkspaceFolder folder = CreateFolder(normalizedPath, _getFolderName);

			var after = new WorkspaceFoldersSnapshot(
				before.Version + 1,
				Array.AsReadOnly<string>([.. before.RootFolderPaths, normalizedPath]),
				Array.AsReadOnly<WorkspaceFolder>([.. before.Folders, folder])
			);

			Volatile.Write(ref _snapshot, after);

			return new WorkspaceFoldersChangedEventArgs(previous: before, snapshot: after, addedRootFolderPaths: [normalizedPath], removedRootFolderPaths: []);
		}
	}

	/// <summary>Removes a root when the set holds it.</summary>
	/// <param name="folderPath">The root folder to remove.</param>
	/// <returns>The change that was applied, or <see langword="null"/> when the set did not hold the root.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="NotSupportedException">The path uses a form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">The path exceeds the host path-length limit.</exception>
	internal WorkspaceFoldersChangedEventArgs? Remove(string folderPath)
	{
		string normalizedPath = LocalPath.NormalizeRoots([folderPath], _identityPolicy, nameof(folderPath))[0];

		lock (_syncRoot)
		{
			WorkspaceFoldersSnapshot before = _snapshot;
			int index = IndexOf(before.RootFolderPaths, normalizedPath);

			if (index < 0)
				return null;

			string removedPath = before.RootFolderPaths[index];

			var after = new WorkspaceFoldersSnapshot(
				before.Version + 1,
				Array.AsReadOnly<string>([.. before.RootFolderPaths.Where((_, i) => i != index)]),
				Array.AsReadOnly<WorkspaceFolder>([.. before.Folders.Where((_, i) => i != index)])
			);

			Volatile.Write(ref _snapshot, after);

			return new WorkspaceFoldersChangedEventArgs(previous: before, snapshot: after, addedRootFolderPaths: [], removedRootFolderPaths: [removedPath]);
		}
	}

	/// <summary>Finds the folders that joined and left between two snapshots.</summary>
	/// <param name="before">The snapshot the server last learned.</param>
	/// <param name="after">The snapshot to bring it to.</param>
	/// <returns>
	/// The folders only <paramref name="after"/> holds and the folders only <paramref name="before"/> holds,
	/// compared by URI.
	/// </returns>
	internal static (IReadOnlyList<WorkspaceFolder> Added, IReadOnlyList<WorkspaceFolder> Removed) Difference(
		WorkspaceFoldersSnapshot before,
		WorkspaceFoldersSnapshot after
	)
	{
		HashSet<string> beforeUris = [.. before.Folders.Select(static folder => folder.Uri)];
		HashSet<string> afterUris = [.. after.Folders.Select(static folder => folder.Uri)];

		return (
			[.. after.Folders.Where(folder => !beforeUris.Contains(folder.Uri))],
			[.. before.Folders.Where(folder => !afterUris.Contains(folder.Uri))]
		);
	}

	private int IndexOf(IReadOnlyList<string> paths, string normalizedPath)
	{
		var target = DocumentUri.FromLocalPath(normalizedPath);

		for (int i = 0; i < paths.Count; i++)
		{
			if (_identityPolicy.Comparer.Equals(DocumentUri.FromLocalPath(paths[i]), target))
				return i;
		}

		return -1;
	}

	private static WorkspaceFolder CreateFolder(string normalizedPath, Func<string, string>? folderName)
	{
		string? name = folderName?.Invoke(normalizedPath);

		return new WorkspaceFolder(
			FileUriConversion.FromPath(normalizedPath),
			string.IsNullOrWhiteSpace(name) ? GetFolderName(normalizedPath) : name
		);
	}

	/// <summary>Derives the workspace-folder display name from the normalized workspace root path.</summary>
	/// <param name="workspaceRootFolderPath">The normalized workspace root path.</param>
	/// <returns>The folder name to advertise to the language server.</returns>
	private static string GetFolderName(string workspaceRootFolderPath)
	{
		string trimmedWorkspaceRootFolderPath = workspaceRootFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

		if (trimmedWorkspaceRootFolderPath.Length == 0)
			trimmedWorkspaceRootFolderPath = workspaceRootFolderPath;

		string folderName = Path.GetFileName(trimmedWorkspaceRootFolderPath);

		if (!string.IsNullOrEmpty(folderName))
			return folderName;

		// A filesystem root (for example "C:\" or "/") has no file name; report the root itself rather than its
		// drive or separator, so the advertised name is not the misleading "C:".
		string rootPath = Path.GetPathRoot(workspaceRootFolderPath) ?? string.Empty;

		if (!string.IsNullOrEmpty(rootPath))
			return rootPath;

		return workspaceRootFolderPath;
	}
}
