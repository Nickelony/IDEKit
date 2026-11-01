using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nickelony.Repository.Tests;

/// <summary>Reads the repository's project and source files once per run and answers structural questions about them.</summary>
internal static class RepositoryModel
{
	private static readonly string[] s_skippedFolders = [".git", ".vs", "bin", "obj", "node_modules"];

	// The folders below which the project files sit. A project below tests is a test project, and one below samples is a sample.
	private static readonly string[] s_projectFolders = ["src", "samples", "tests"];

	// The folders of the families whose packages declare one flat namespace each.
	private static readonly string[] s_flatNamespaceFolders = ["src/LanguageServer/", "src/KeyBindings/", "src/QuickPick/", "src/Matching/"];

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_projects = new(LoadProjects);

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_languagePackages = new(FindLanguagePackages);

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_flatNamespacePackages = new(FindFlatNamespacePackages);

	private static readonly Dictionary<string, SourceFile> s_sources = new(StringComparer.Ordinal);

	/// <summary>The provider framework, which every language package builds on.</summary>
	internal const string ProviderPackage = "Nickelony.LanguageServer.Provider";

	/// <summary>The one flat namespace that every file of an internal-helper folder declares.</summary>
	internal const string FlatInfrastructureNamespace = "Nickelony.Infrastructure";

	/// <summary>The folder below which each subfolder is one shared test tree of the editor bindings.</summary>
	internal const string SharedTreesFolder = "tests/IDEKit/Shared";

	/// <summary>The folder below which each subfolder is one shared test tree of the quick-pick toolkit packages.</summary>
	internal const string QuickPickSharedTreesFolder = "tests/QuickPick/Shared";

	/// <summary>The folder below which each subfolder is one shared test tree of the sample heads.</summary>
	internal const string SamplesSharedTreesFolder = "tests/Samples/Shared";

	/// <summary>Every folder below which each subfolder is one shared test tree.</summary>
	internal static IReadOnlyList<string> SharedTreeFolders { get; } = [SharedTreesFolder, QuickPickSharedTreesFolder, SamplesSharedTreesFolder];

	/// <summary>
	/// Every folder of source that more than one project compiles: the subfolders of <c>shared/</c> except <c>docs</c>, the shared test trees,
	/// and the <c>TestSupport</c> folders. The guards and the reports read this one list.
	/// </summary>
	internal static IReadOnlyList<SharedHome> SharedHomes { get; } =
	[
		new(Folder: "shared/Editor", Kind: SharedHomeKind.Editor, Suffix: "", FolderDerived: true),
		new(Folder: "shared/Editor.LanguageFeatures", Kind: SharedHomeKind.Editor, Suffix: ".LanguageFeatures", FolderDerived: true),
		new(Folder: "shared/Editor.Markdown", Kind: SharedHomeKind.Editor, Suffix: ".Markdown", FolderDerived: true),
		new(Folder: "shared/Editor.TextMate", Kind: SharedHomeKind.Editor, Suffix: ".TextMate", FolderDerived: true),

		new(
			Folder: "shared/Infrastructure",
			Kind: SharedHomeKind.Neutral,
			Suffix: FlatInfrastructureNamespace,
			FolderDerived: false,
			InternalHelpers: true
		),

		new(Folder: "shared/KeyBindings", Kind: SharedHomeKind.KeyBindings, Suffix: "", FolderDerived: true),
		new(Folder: "shared/Primitives", Kind: SharedHomeKind.Primitive, Suffix: "", FolderDerived: true, SelectsVisibility: true),
		new(Folder: "shared/QuickPick", Kind: SharedHomeKind.QuickPick, Suffix: "", FolderDerived: true),
		new(Folder: "shared/Samples", Kind: SharedHomeKind.Neutral, Suffix: "Nickelony.Samples", FolderDerived: false),
		new(Folder: $"{SharedTreesFolder}/Editor.Tests", Kind: SharedHomeKind.Editor, Suffix: ".Tests", FolderDerived: false),

		new(
			Folder: $"{SharedTreesFolder}/Editor.LanguageFeatures.Tests",
			Kind: SharedHomeKind.Editor,
			Suffix: ".LanguageFeatures.Tests",
			FolderDerived: false
		),

		new(Folder: $"{SharedTreesFolder}/Editor.Markdown.Tests", Kind: SharedHomeKind.Editor, Suffix: ".Markdown.Tests", FolderDerived: false),
		new(Folder: $"{SharedTreesFolder}/Editor.TextMate.Tests", Kind: SharedHomeKind.Editor, Suffix: ".TextMate.Tests", FolderDerived: false),
		new(Folder: $"{QuickPickSharedTreesFolder}/Presenter.Tests", Kind: SharedHomeKind.QuickPick, Suffix: ".Tests", FolderDerived: false),
		new(Folder: $"{SamplesSharedTreesFolder}/Samples.Tests", Kind: SharedHomeKind.Sample, Suffix: ".Tests", FolderDerived: false),
		new(Folder: "tests/IDEKit/TestSupport", Kind: SharedHomeKind.Neutral, Suffix: "Nickelony.IDEKit.Testing", FolderDerived: false),
		new(Folder: "tests/KeyBindings/TestSupport", Kind: SharedHomeKind.Neutral, Suffix: "Nickelony.KeyBindings.Testing", FolderDerived: false),
		new(Folder: "tests/QuickPick/TestSupport", Kind: SharedHomeKind.Neutral, Suffix: "Nickelony.QuickPick.Testing", FolderDerived: false),

		new(
			Folder: "tests/LanguageServer/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Suffix: "Nickelony.LanguageServer.Testing",
			FolderDerived: false
		),

		new(Folder: "tests/TestSupport", Kind: SharedHomeKind.Neutral, Suffix: "Nickelony.Testing", FolderDerived: false),
	];

	/// <summary>
	/// The folders of <c>shared/</c> that hold internal helpers: source that several assemblies compile and no host sees, so each file declares
	/// internal types only. Every file in these folders declares the flat <c>Nickelony.Infrastructure</c> namespace.
	/// </summary>
	internal static IEnumerable<string> InternalHelperFolders => SharedHomes.Where(home => home.InternalHelpers).Select(home => home.Folder);

	/// <summary>
	/// The IDEKit folders and the folders of a shared editor home, as repository paths, whose files declare internal types only and so keep
	/// the namespace of their parent folder. A folder joins this list in the change that makes all its types internal.
	/// </summary>
	internal static IReadOnlyList<string> InternalOnlyFolders { get; } =
	[
		"shared/Editor.LanguageFeatures/Presentation",
		"src/IDEKit/AvalonEdit/Nickelony.IDEKit.AvalonEdit.LanguageFeatures/Presentation",
		"src/IDEKit/AvaloniaEdit/Nickelony.IDEKit.AvaloniaEdit.LanguageFeatures/Presentation",
		"src/IDEKit/Nickelony.IDEKit.Core/Bookmarks/Sidecar",
		"src/IDEKit/Nickelony.IDEKit.Workspace/Documents/Store",
		"src/IDEKit/Nickelony.IDEKit.Workspace/FileSystem/Local",
		"src/IDEKit/Nickelony.IDEKit.Workspace.Views/Collaborators",
		"src/IDEKit/Nickelony.IDEKit.Workspace.Views/Coordination/Collaborators",
	];

	/// <summary>The shared home that holds the file, or <see langword="null"/> when the file sits under no declared home.</summary>
	internal static SharedHome? SharedHomeOf(string relativePath) =>
		SharedHomes.FirstOrDefault(home => relativePath.StartsWith(home.Folder + "/", StringComparison.Ordinal));

	/// <summary>Every project file below <c>src</c>, <c>samples</c> and <c>tests</c>.</summary>
	internal static IReadOnlyList<ProjectFile> Projects => s_projects.Value;

	/// <summary>The library projects below <c>src</c>.</summary>
	internal static IEnumerable<ProjectFile> SourceProjects => Projects.Where(project => !project.IsTestProject && !project.IsSampleProject);

	/// <summary>
	/// The sample applications below <c>samples</c>, which are no library and no test project, so the tier and package guards never see them.
	/// </summary>
	internal static IEnumerable<ProjectFile> SampleProjects => Projects.Where(project => project.IsSampleProject);

	/// <summary>The library projects below a repository folder.</summary>
	/// <remarks>The call fails when the folder holds none, so a stale folder name cannot leave a guard with nothing to read.</remarks>
	internal static IReadOnlyList<ProjectFile> SourceProjectsUnder(string folder)
	{
		string prefix = folder.TrimEnd('/') + "/";
		ProjectFile[] found = [.. SourceProjects.Where(project => project.RelativePath.StartsWith(prefix, StringComparison.Ordinal))];

		if (found.Length == 0)
		{
			Assert.Fail(
				$"No library project sits below '{folder}', so a guard that reads it checks nothing. "
					+ $"If the folder was renamed, update its name in the guard or in {nameof(RepositoryModel)}."
			);
		}

		return found;
	}

	/// <summary>
	/// The language packages: the libraries that reference the provider framework, so a new language needs no edit of a guard.
	/// The provider itself is not one.
	/// </summary>
	/// <remarks>Reading the list fails when the provider project is missing or no library references it.</remarks>
	internal static IReadOnlyList<ProjectFile> LanguagePackages => s_languagePackages.Value;

	/// <summary>
	/// The libraries that declare one flat namespace per package: the LanguageServer, KeyBindings, QuickPick and Matching families.
	/// </summary>
	/// <remarks>Reading the list fails when the folder of a family holds no library.</remarks>
	internal static IReadOnlyList<ProjectFile> FlatNamespacePackages => s_flatNamespacePackages.Value;

	/// <summary>Reports whether a repository path lies in a family whose packages declare one flat namespace each.</summary>
	internal static bool IsFlatNamespacePath(string relativePath) =>
		s_flatNamespaceFolders.Any(folder => relativePath.StartsWith(folder, StringComparison.Ordinal));

	/// <summary>The namespaces that the sources of a project declare, under the project's own symbols.</summary>
	internal static IReadOnlyList<string> DeclaredNamespaces(ProjectFile project)
	{
		HashSet<string> declared = new(StringComparer.Ordinal);

		foreach (string path in project.Sources)
		{
			foreach (string name in Source(path).Namespaces([.. project.DefineConstants]))
				declared.Add(name);
		}

		return [.. declared.Order(StringComparer.Ordinal)];
	}

	internal static ProjectFile Project(string name)
	{
		return Projects.FirstOrDefault(project => project.Name == name)
			?? throw new InvalidOperationException($"The repository holds no project named '{name}'. If the project was renamed, update the name in the guard.");
	}

	internal static bool HasProject(string name) => Projects.Any(project => project.Name == name);

	/// <summary>Reads a source file once and returns the cached instance afterwards.</summary>
	internal static SourceFile Source(string relativePath)
	{
		lock (s_sources)
		{
			if (!s_sources.TryGetValue(relativePath, out SourceFile? source))
			{
				source = new SourceFile(relativePath, File.ReadAllText(Path.Combine(RepositoryPaths.Root(), relativePath)));
				s_sources[relativePath] = source;
			}

			return source;
		}
	}

	/// <summary>The C# files below the given repository folders, sorted, as paths below the repository root.</summary>
	/// <remarks>The call fails when a folder is missing or holds no C# file, because a guard that reads it would check nothing.</remarks>
	internal static IReadOnlyList<string> SourcePathsUnder(params string[] folders)
	{
		string root = RepositoryPaths.Root();
		List<string> paths = [];
		List<string> empty = [];

		foreach (string folder in folders)
		{
			string directory = Path.Combine(root, folder);

			string[] found = Directory.Exists(directory)
				? [.. EnumerateFiles(directory, "*.cs").Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))]
				: [];

			if (found.Length == 0)
				empty.Add(folder);

			paths.AddRange(found);
		}

		if (empty.Count > 0)
			FailOnStaleFolders(empty, "C# file");

		return [.. paths.OrderBy(path => path, StringComparer.Ordinal)];
	}

	/// <summary>The direct subfolders of a repository folder, as paths below the repository root.</summary>
	/// <remarks>The call fails when the folder is missing or holds no subfolder, because a guard that reads it would check nothing.</remarks>
	internal static IReadOnlyList<string> SubfoldersOf(string folder)
	{
		string directory = RepositoryPaths.Below(folder.Split('/'));

		string[] subfolders = Directory.Exists(directory)
			? [
				.. Directory
					.EnumerateDirectories(directory)
					.Select(Path.GetFileName)
					.OfType<string>()
					.Where(name => !s_skippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
					.Order(StringComparer.Ordinal)
					.Select(name => folder + "/" + name),
			]
			: [];

		if (subfolders.Length == 0)
			FailOnStaleFolders([folder], "subfolder");

		return subfolders;
	}

	/// <summary>The public API baselines of the libraries below <c>src</c>, sorted, as absolute paths.</summary>
	/// <remarks>The call fails when <c>src</c> holds no baseline, because a guard that reads the public surface would check nothing.</remarks>
	internal static IReadOnlyList<string> PublicApiBaselines()
	{
		string[] baselines =
		[
			.. new[] { "PublicAPI.Shipped.txt", "PublicAPI.Unshipped.txt" }
				.SelectMany(name => EnumerateFiles(RepositoryPaths.Below("src"), name))
				.Order(StringComparer.Ordinal),
		];

		Assert.IsNotEmpty(
			baselines,
			"The folder 'src' holds no PublicAPI.Shipped.txt or PublicAPI.Unshipped.txt, so a guard that reads the public surface checks nothing. "
				+ "If the baseline files were renamed, update their names in RepositoryModel."
		);

		return baselines;
	}

	private static void FailOnStaleFolders(IReadOnlyList<string> folders, string content)
	{
		Assert.Fail(
			$"These folders are missing or hold no {content}: {string.Join(", ", folders.Select(folder => $"'{folder}'"))}. "
				+ "A guard that reads them checks nothing. "
				+ $"If a folder was renamed, update its name in the guard or in {nameof(RepositoryModel)}."
		);
	}

	/// <summary>Enumerates files below a folder, leaving out build output, version control and scratch folders.</summary>
	internal static IEnumerable<string> EnumerateFiles(string directory, string pattern)
	{
		Stack<string> pending = new();
		pending.Push(directory);

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			foreach (string child in Directory.EnumerateDirectories(current))
			{
				if (!s_skippedFolders.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
					pending.Push(child);
			}

			foreach (string file in Directory.EnumerateFiles(current, pattern))
				yield return file;
		}
	}

	private static IReadOnlyList<ProjectFile> LoadProjects()
	{
		string root = RepositoryPaths.Root();
		List<string> files = [];
		List<string> empty = [];

		foreach (string folder in s_projectFolders)
		{
			string directory = Path.Combine(root, folder);
			string[] found = Directory.Exists(directory) ? [.. EnumerateFiles(directory, "*.csproj")] : [];

			if (found.Length == 0)
				empty.Add(folder);

			files.AddRange(found);
		}

		if (empty.Count > 0)
			FailOnStaleFolders(empty, "project file");

		return [.. files.OrderBy(path => path, StringComparer.Ordinal).Select(ProjectFile.Load)];
	}

	private static IReadOnlyList<ProjectFile> FindLanguagePackages()
	{
		_ = Project(ProviderPackage);

		ProjectFile[] found = [.. SourceProjects.Where(project => project.ProjectReferences.Contains(ProviderPackage, StringComparer.Ordinal))];

		Assert.IsNotEmpty(
			found,
			$"No library references '{ProviderPackage}', so a guard that reads the language packages checks nothing. "
				+ $"If the provider project was renamed, update {nameof(ProviderPackage)} in {nameof(RepositoryModel)}."
		);

		return found;
	}

	private static IReadOnlyList<ProjectFile> FindFlatNamespacePackages()
	{
		foreach (string folder in s_flatNamespaceFolders)
			_ = SourceProjectsUnder(folder);

		return [.. SourceProjects.Where(project => IsFlatNamespacePath(project.RelativePath))];
	}
}
