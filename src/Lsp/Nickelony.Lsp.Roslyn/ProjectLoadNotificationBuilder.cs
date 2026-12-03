using System.IO.Enumeration;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Builds the notifications that ask the Roslyn language server to load the solutions and projects
/// under the workspace roots.
/// </summary>
/// <remarks>
/// <para>
/// A root that holds exactly one <c>.sln</c> or <c>.slnx</c> file at its top
/// level contributes a <c>solution/open</c> notification for it. The language's project files under the other roots go
/// into one <c>project/open</c> notification.
/// </para>
/// <para>
/// The walk for project files skips these entries, and it visits the shallower folders first:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The <c>bin</c>, <c>obj</c> and <c>node_modules</c> folders, hidden folders, and folders whose name starts
/// with a dot.
/// </description>
/// </item>
/// <item>
/// <description>Every link, which is an entry with a link target, such as a symbolic link or a junction.</description>
/// </item>
/// </list>
/// <para>
/// A folder of a cloud-sync provider is no link,
/// so a synced workspace loads like any other. <see cref="RoslynLanguageServerOptions.MaxAutoLoadProjects"/>
/// and <see cref="RoslynLanguageServerOptions.MaxAutoLoadFolders"/> bound the walk, which stops at the folder cap
/// with the projects found so far. A solution is opened whole.
/// </para>
/// </remarks>
internal static class ProjectLoadNotificationBuilder
{
	internal const string SolutionOpenMethod = "solution/open";

	internal const string ProjectOpenMethod = "project/open";

	private static readonly string[] s_solutionFileExtensions = [".sln", ".slnx"];

	private static readonly string[] s_skippedFolderNames = ["bin", "obj", "node_modules"];

	private static readonly EnumerationOptions s_enumerationOptions = new()
	{
		// The links are left out by the predicate of ListEntries, because the reparse-point attribute also marks a cloud-sync placeholder.
		AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
		IgnoreInaccessible = true,
		RecurseSubdirectories = false,
	};

	/// <summary>Builds the notifications for one session start.</summary>
	/// <returns>
	/// The <c>solution/open</c> notifications in root order, then the <c>project/open</c> notification when a project
	/// file of any of the languages was found.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal static IReadOnlyList<SessionStartNotification> Build(
		IReadOnlyList<RoslynLanguageDescriptor> descriptors,
		RoslynLanguageServerOptions options,
		IReadOnlyList<string> workspaceRootFolderPaths,
		CancellationToken cancellationToken
	)
	{
		int? maxAutoLoadProjects = options.MaxAutoLoadProjects;

		if (maxAutoLoadProjects is 0)
			return [];

		var notifications = new List<SessionStartNotification>();
		var projectFilePaths = new List<string>();
		var seenProjectFilePaths = new HashSet<string>(StringComparer.Ordinal);
		var folderBudget = new FolderBudget(options.MaxAutoLoadFolders);

		string[] projectFileExtensions = [.. descriptors.Select(descriptor => descriptor.ProjectFileExtension)];

		for (int i = 0; i < workspaceRootFolderPaths.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string root = workspaceRootFolderPaths[i];

			if (!Directory.Exists(root))
				continue;

			if (FindSingleSolution(root) is { } solutionFilePath)
			{
				notifications.Add(
					new SessionStartNotification(SolutionOpenMethod, new JsonObject { ["solution"] = FileUriConversion.FromPath(solutionFilePath) })
				);

				continue;
			}

			CollectProjectFiles(root, projectFileExtensions, maxAutoLoadProjects, folderBudget, projectFilePaths, seenProjectFilePaths, cancellationToken);
		}

		if (projectFilePaths.Count > 0)
		{
			var projects = new JsonArray();

			for (int i = 0; i < projectFilePaths.Count; i++)
				projects.Add(FileUriConversion.FromPath(projectFilePaths[i]));

			notifications.Add(new SessionStartNotification(ProjectOpenMethod, new JsonObject { ["projects"] = projects }));
		}

		return notifications;
	}

	/// <summary>Finds the one solution file at the top level of a root.</summary>
	/// <param name="root">The root folder.</param>
	/// <returns>The solution file path, or <see langword="null"/> when the root holds none or more than one.</returns>
	private static string? FindSingleSolution(string root)
	{
		string? found = null;

		foreach (string filePath in ListEntries(root, directories: false))
		{
			if (!IsSolutionFile(filePath))
				continue;

			if (found is not null)
				return null;

			found = filePath;
		}

		return found;
	}

	/// <summary>Collects the project files under a root, shallower folders first, until a cap is reached.</summary>
	/// <param name="root">The root folder.</param>
	/// <param name="projectFileExtensions">
	/// The project file extension of each language, for example <c>.csproj</c>.
	/// </param>
	/// <param name="maxProjectFiles">
	/// The cap on the collected project files across every root, or <see langword="null"/> for none.
	/// </param>
	/// <param name="folderBudget">The folders still open to the walk across every root.</param>
	/// <param name="projectFilePaths">The collected project file paths, in walk order.</param>
	/// <param name="seenProjectFilePaths">
	/// The collected paths, so a project under two nested roots is opened once.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the walk before each folder.</param>
	private static void CollectProjectFiles(
		string root,
		string[] projectFileExtensions,
		int? maxProjectFiles,
		FolderBudget folderBudget,
		List<string> projectFilePaths,
		HashSet<string> seenProjectFilePaths,
		CancellationToken cancellationToken
	)
	{
		var pending = new Queue<string>();

		if (folderBudget.TryReserve())
			pending.Enqueue(root);

		while (pending.Count > 0 && !(projectFilePaths.Count >= maxProjectFiles))
		{
			cancellationToken.ThrowIfCancellationRequested();

			string directory = pending.Dequeue();

			string[] files = [.. ListEntries(directory, directories: false)];
			Array.Sort(files, StringComparer.Ordinal);

			foreach (string filePath in files)
			{
				if (projectFilePaths.Count >= maxProjectFiles)
					return;

				if (HasProjectFileExtension(filePath, projectFileExtensions) && seenProjectFilePaths.Add(filePath))
					projectFilePaths.Add(filePath);
			}

			string[] subdirectories = [.. ListEntries(directory, directories: true)];
			Array.Sort(subdirectories, StringComparer.Ordinal);

			foreach (string subdirectory in subdirectories)
			{
				if (IsSkippedFolder(Path.GetFileName(subdirectory)))
					continue;

				if (!folderBudget.TryReserve())
					break;

				pending.Enqueue(subdirectory);
			}
		}
	}

	/// <summary>
	/// Lists the files or the folders that a folder holds, without the hidden, the system and the link entries.
	/// </summary>
	/// <param name="folder">The folder to list.</param>
	/// <param name="directories">
	/// <see langword="true"/> to list the folders; <see langword="false"/> to list the files.
	/// </param>
	/// <returns>The full paths of the entries, in no particular order.</returns>
	private static FileSystemEnumerable<string> ListEntries(string folder, bool directories)
	{
		return new(folder, static (ref FileSystemEntry entry) => entry.ToFullPath(), s_enumerationOptions)
		{
			ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.IsDirectory == directories && !FileSystemLinkProbe.IsLink(ref entry),
		};
	}

	private static bool HasProjectFileExtension(string filePath, string[] projectFileExtensions)
	{
		string extension = Path.GetExtension(filePath);

		for (int i = 0; i < projectFileExtensions.Length; i++)
		{
			if (string.Equals(extension, projectFileExtensions[i], StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	private static bool IsSolutionFile(string filePath)
	{
		string extension = Path.GetExtension(filePath);

		for (int i = 0; i < s_solutionFileExtensions.Length; i++)
		{
			if (string.Equals(extension, s_solutionFileExtensions[i], StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	private static bool IsSkippedFolder(string folderName)
	{
		if (folderName.StartsWith('.'))
			return true;

		for (int i = 0; i < s_skippedFolderNames.Length; i++)
		{
			if (string.Equals(folderName, s_skippedFolderNames[i], StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Counts the folders a walk may still queue across every root, so a cap bounds the walk and the queue alike.
	/// </summary>
	private sealed class FolderBudget(int? maxFolders)
	{
		private int? _remaining = maxFolders;

		/// <summary>Takes one folder from the budget.</summary>
		/// <returns>
		/// <see langword="true"/> when the folder may be walked; <see langword="false"/> when the cap is spent.
		/// </returns>
		internal bool TryReserve()
		{
			if (_remaining is not { } remaining)
				return true;

			if (remaining == 0)
				return false;

			_remaining = remaining - 1;

			return true;
		}
	}
}
