using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Reads the repository's project and source files once per run and answers structural questions about them.
/// </summary>
internal static class RepositoryModel
{
	// The folders below which the project files sit. A project below tests is a test project, one below samples is a sample, and one below
	// benchmarks is a benchmark project.
	private static readonly string[] s_projectFolders = ["src", "samples", "benchmarks", "tests"];

	// The folders of the packages that declare one flat namespace each. A Toolkit package that no entry names derives the namespace of a file from
	// its folder.
	private static readonly string[] s_flatNamespaceFolders =
	[
		"src/Lsp/",
		"src/Toolkit/Commands/",
		"src/Toolkit/TreeList/",
		"src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Wpf/",
		"src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Avalonia/",
		"src/Toolkit/KeyBindings/",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Wpf/",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Avalonia/",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Files/",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Commands/",
		"src/Toolkit/Nickelony.Toolkit.AtomicFiles/",
		"src/Toolkit/Nickelony.Toolkit.ColorSpaces/",
		"src/Toolkit/Nickelony.Toolkit.TextFiles/",
		"src/Toolkit/Nickelony.Toolkit.EditorConfig/",
		"src/Toolkit/Nickelony.Toolkit.TextDiff/",
		"src/Toolkit/Nickelony.Toolkit.FindPattern/",
		"src/Toolkit/Nickelony.Toolkit.WorkspaceState/",
		"src/Toolkit/Nickelony.Toolkit.FileEnumeration/",
		"src/Toolkit/Nickelony.Toolkit.FileSearch/",
		"src/Toolkit/Nickelony.Toolkit.FileWatching/",
		"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/",
		"src/Toolkit/Nickelony.Toolkit.LocalPaths/",
		"src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess/",
		"src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess.Windows/",
		"src/Toolkit/Undo/",
	];

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_projects = new(LoadProjects);

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_languagePackages = new(FindLanguagePackages);

	private static readonly Lazy<IReadOnlyList<ProjectFile>> s_flatNamespacePackages = new(FindFlatNamespacePackages);

	private static readonly Dictionary<string, SourceFile> s_sources = new(StringComparer.Ordinal);

	/// <summary>The provider framework, which every language package builds on.</summary>
	internal const string ProviderPackage = "Nickelony.Lsp.Provider";

	/// <summary>The folder below which each subfolder is one shared test tree of the editor bindings.</summary>
	internal const string SharedTreesFolder = "tests/CodeKit/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the quick-pick toolkit packages.
	/// </summary>
	internal const string QuickPickSharedTreesFolder = "tests/Toolkit/QuickPick/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the UI-dispatcher adapter packages.
	/// </summary>
	internal const string AsyncCoordinationSharedTreesFolder = "tests/Toolkit/AsyncCoordination/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the message box adapter packages.
	/// </summary>
	internal const string MessageBoxSharedTreesFolder = "tests/Toolkit/MessageBox/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the modal host adapter packages.
	/// </summary>
	internal const string ModalSharedTreesFolder = "tests/Toolkit/Modal/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the dialog adapter packages.
	/// </summary>
	internal const string DialogsSharedTreesFolder = "tests/Toolkit/Dialogs/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the color picker adapter packages.
	/// </summary>
	internal const string ColorPickerSharedTreesFolder = "tests/Toolkit/ColorPicker/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the tree list adapter packages.
	/// </summary>
	internal const string TreeListSharedTreesFolder = "tests/Toolkit/TreeList/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the drag and drop adapter packages.
	/// </summary>
	internal const string DragAndDropSharedTreesFolder = "tests/Toolkit/DragAndDrop/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the command-surface adapter packages.
	/// </summary>
	internal const string CommandsSharedTreesFolder = "tests/Toolkit/Commands/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the localization adapter packages.
	/// </summary>
	internal const string LocalizationSharedTreesFolder = "tests/Toolkit/Localization/Shared";

	/// <summary>
	/// The folder below which each subfolder is one shared test tree of the key-binding adapter packages.
	/// </summary>
	internal const string KeyBindingsSharedTreesFolder = "tests/Toolkit/KeyBindings/Shared";

	/// <summary>The folder below which each subfolder is one shared test tree of the sample heads.</summary>
	internal const string SamplesSharedTreesFolder = "tests/Samples/Shared";

	/// <summary>Every folder below which each subfolder is one shared test tree.</summary>
	internal static IReadOnlyList<string> SharedTreeFolders { get; } =
	[
		SharedTreesFolder,
		QuickPickSharedTreesFolder,
		AsyncCoordinationSharedTreesFolder,
		LocalizationSharedTreesFolder,
		CommandsSharedTreesFolder,
		MessageBoxSharedTreesFolder,
		ModalSharedTreesFolder,
		DialogsSharedTreesFolder,
		TreeListSharedTreesFolder,
		ColorPickerSharedTreesFolder,
		DragAndDropSharedTreesFolder,
		KeyBindingsSharedTreesFolder,
		SamplesSharedTreesFolder,
	];

	/// <summary>
	/// Every folder of source that more than one project compiles: the subfolders of <c>shared/</c> except <c>docs</c>,
	/// the shared test trees, and the <c>TestSupport</c> folders. The guards and the reports read this one list.
	/// </summary>
	internal static IReadOnlyList<SharedHome> SharedHomes { get; } =
	[
		new(Folder: "shared/Editor", Kind: SharedHomeKind.Editor, Namespace: "Nickelony.CodeKit.Editor.{Engine}", FolderDerived: true),

		new(
			Folder: "shared/Editor.LanguageFeatures",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.LanguageFeatures.{Engine}",
			FolderDerived: true
		),

		new(Folder: "shared/Editor.Markdown", Kind: SharedHomeKind.Editor, Namespace: "Nickelony.CodeKit.Markdown.{Engine}", FolderDerived: true),

		new(Folder: "shared/Editor.Chat", Kind: SharedHomeKind.Editor, Namespace: "Nickelony.CodeKit.Chat.{Engine}", FolderDerived: true),

		new(
			Folder: "shared/Editor.Documents.Views",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.Documents.Views.{Engine}",
			FolderDerived: false
		),

		new(Folder: "shared/Editor.TextMate", Kind: SharedHomeKind.Editor, Namespace: "Nickelony.CodeKit.TextMate.{Engine}", FolderDerived: true),
		new(Folder: "shared/KeyBindings", Kind: SharedHomeKind.KeyBindings, Namespace: "Nickelony.Toolkit.KeyBindings.{Engine}", FolderDerived: true),
		new(Folder: "shared/QuickPick", Kind: SharedHomeKind.QuickPick, Namespace: "Nickelony.Toolkit.QuickPick.{Engine}", FolderDerived: true),

		new(
			Folder: "shared/AsyncCoordination",
			Kind: SharedHomeKind.AsyncCoordination,
			Namespace: "Nickelony.Toolkit.AsyncCoordination.{Engine}",
			FolderDerived: false
		),

		new(
			Folder: "shared/Commands.Surface",
			Kind: SharedHomeKind.Commands,
			Namespace: "Nickelony.Toolkit.Commands.Surface.{Engine}",
			FolderDerived: false
		),

		new(Folder: "shared/MessageBox", Kind: SharedHomeKind.MessageBox, Namespace: "Nickelony.Toolkit.MessageBox.{Engine}", FolderDerived: false),
		new(Folder: "shared/Modal", Kind: SharedHomeKind.Modal, Namespace: "Nickelony.Toolkit.Modal.{Engine}", FolderDerived: false),
		new(Folder: "shared/Dialogs", Kind: SharedHomeKind.Dialogs, Namespace: "Nickelony.Toolkit.Dialogs.{Engine}", FolderDerived: false),
		new(Folder: "shared/TreeList", Kind: SharedHomeKind.TreeList, Namespace: "Nickelony.Toolkit.TreeList.{Engine}", FolderDerived: false),

		new(
			Folder: "shared/ColorPicker",
			Kind: SharedHomeKind.ColorPicker,
			Namespace: "Nickelony.Toolkit.ColorPicker.{Engine}",
			FolderDerived: false
		),

		new(
			Folder: "shared/DragAndDrop",
			Kind: SharedHomeKind.DragAndDrop,
			Namespace: "Nickelony.Toolkit.DragAndDrop.{Engine}",
			FolderDerived: false
		),

		new(
			Folder: "shared/Localization",
			Kind: SharedHomeKind.Localization,
			Namespace: "Nickelony.Toolkit.Localization.{Engine}",
			FolderDerived: false
		),

		new(Folder: "shared/Samples", Kind: SharedHomeKind.Neutral, Namespace: "Nickelony.Samples", FolderDerived: false),

		new(
			Folder: $"{SharedTreesFolder}/Editor.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.Editor.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SharedTreesFolder}/Editor.LanguageFeatures.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.LanguageFeatures.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SharedTreesFolder}/Editor.Markdown.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.Markdown.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SharedTreesFolder}/Editor.Chat.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.Chat.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SharedTreesFolder}/Editor.Documents.Views.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.Documents.Views.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SharedTreesFolder}/Editor.TextMate.Tests",
			Kind: SharedHomeKind.Editor,
			Namespace: "Nickelony.CodeKit.TextMate.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{QuickPickSharedTreesFolder}/Presenter.Tests",
			Kind: SharedHomeKind.QuickPick,
			Namespace: "Nickelony.Toolkit.QuickPick.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{AsyncCoordinationSharedTreesFolder}/Dispatcher.Tests",
			Kind: SharedHomeKind.AsyncCoordination,
			Namespace: "Nickelony.Toolkit.AsyncCoordination.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{TreeListSharedTreesFolder}/View.Tests",
			Kind: SharedHomeKind.TreeList,
			Namespace: "Nickelony.Toolkit.TreeList.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{DragAndDropSharedTreesFolder}/Presenter.Tests",
			Kind: SharedHomeKind.DragAndDrop,
			Namespace: "Nickelony.Toolkit.DragAndDrop.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{ColorPickerSharedTreesFolder}/Controls.Tests",
			Kind: SharedHomeKind.ColorPicker,
			Namespace: "Nickelony.Toolkit.ColorPicker.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{MessageBoxSharedTreesFolder}/Presenter.Tests",
			Kind: SharedHomeKind.MessageBox,
			Namespace: "Nickelony.Toolkit.MessageBox.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{DialogsSharedTreesFolder}/Service.Tests",
			Kind: SharedHomeKind.Dialogs,
			Namespace: "Nickelony.Toolkit.Dialogs.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{ModalSharedTreesFolder}/Host.Tests",
			Kind: SharedHomeKind.Modal,
			Namespace: "Nickelony.Toolkit.Modal.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{CommandsSharedTreesFolder}/Emitter.Tests",
			Kind: SharedHomeKind.Commands,
			Namespace: "Nickelony.Toolkit.Commands.Surface.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{LocalizationSharedTreesFolder}/Extension.Tests",
			Kind: SharedHomeKind.Localization,
			Namespace: "Nickelony.Toolkit.Localization.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{KeyBindingsSharedTreesFolder}/Conversion.Tests",
			Kind: SharedHomeKind.KeyBindings,
			Namespace: "Nickelony.Toolkit.KeyBindings.{Engine}.Tests",
			FolderDerived: false
		),

		new(
			Folder: $"{SamplesSharedTreesFolder}/Samples.Tests",
			Kind: SharedHomeKind.Sample,
			Namespace: "Nickelony.Samples.{Engine}.Tests",
			FolderDerived: false
		),

		new(Folder: "tests/CodeKit/TestSupport", Kind: SharedHomeKind.Neutral, Namespace: "Nickelony.CodeKit.Testing", FolderDerived: false),

		new(
			Folder: "tests/Toolkit/Commands/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Namespace: "Nickelony.Toolkit.Commands.Testing",
			FolderDerived: false
		),

		new(
			Folder: "tests/Toolkit/KeyBindings/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Namespace: "Nickelony.Toolkit.KeyBindings.Testing",
			FolderDerived: false
		),

		new(
			Folder: "tests/Toolkit/Localization/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Namespace: "Nickelony.Toolkit.Localization.Testing",
			FolderDerived: false
		),

		new(
			Folder: "tests/Toolkit/QuickPick/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Namespace: "Nickelony.Toolkit.QuickPick.Testing",
			FolderDerived: false
		),

		new(
			Folder: "tests/Toolkit/TreeList/TestSupport",
			Kind: SharedHomeKind.Neutral,
			Namespace: "Nickelony.Toolkit.TreeList.Testing",
			FolderDerived: false
		),

		new(Folder: "tests/Toolkit/TestSupport", Kind: SharedHomeKind.Neutral, Namespace: "Nickelony.Toolkit.Testing", FolderDerived: false),
		new(Folder: "tests/Lsp/TestSupport", Kind: SharedHomeKind.Neutral, Namespace: "Nickelony.Lsp.Testing", FolderDerived: false),
		new(Folder: "tests/TestSupport", Kind: SharedHomeKind.Neutral, Namespace: "Nickelony.Testing", FolderDerived: false),
	];

	/// <summary>
	/// The CodeKit folders and the folders of a shared editor home, as repository paths, whose files declare internal
	/// types only and so keep the namespace of their parent folder. A folder joins this list in the change that makes
	/// all its types internal.
	/// </summary>
	internal static IReadOnlyList<string> InternalOnlyFolders { get; } =
	[
		"shared/Editor.LanguageFeatures/Completion/Commit",
		"shared/Editor.LanguageFeatures/Completion/Snippets",
		"shared/Editor.LanguageFeatures/Presentation",
		"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Wpf/Presentation",
		"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Avalonia/Presentation",
		"src/CodeKit/Editor/Nickelony.CodeKit.Editor/Bookmarks/Sidecar",
		"src/CodeKit/Editor/Nickelony.CodeKit.Editor/Bookmarks/Workspace",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store/Gating",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store/Operations",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store/Results",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store/Tracking",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents/FileSystem/Local",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/TextView",
		"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Coordination/Collaborators",
		"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/Words",
	];

	/// <summary>
	/// The shared home that holds the file, or <see langword="null"/> when the file sits under no declared home.
	/// </summary>
	internal static SharedHome? SharedHomeOf(string relativePath) =>
		SharedHomes.FirstOrDefault(home => relativePath.StartsWith(home.Folder + "/", StringComparison.Ordinal));

	/// <summary>Every project file below <c>src</c>, <c>samples</c>, <c>benchmarks</c> and <c>tests</c>.</summary>
	internal static IReadOnlyList<ProjectFile> Projects => s_projects.Value;

	/// <summary>The library projects below <c>src</c>.</summary>
	internal static IEnumerable<ProjectFile> SourceProjects =>
		Projects.Where(project => !project.IsTestProject && !project.IsSampleProject && !project.IsBenchmarkProject);

	/// <summary>
	/// The sample applications below <c>samples</c>, which are no library and no test project, so the tier and package
	/// guards never see them.
	/// </summary>
	internal static IEnumerable<ProjectFile> SampleProjects => Projects.Where(project => project.IsSampleProject);

	/// <summary>
	/// The benchmark projects below <c>benchmarks</c>, which are no library, sample or test project, so the tier,
	/// package and public-surface guards never see them.
	/// </summary>
	internal static IEnumerable<ProjectFile> BenchmarkProjects => Projects.Where(project => project.IsBenchmarkProject);

	/// <summary>The library projects below a repository folder.</summary>
	/// <remarks>
	/// The call fails when the folder holds none, so a stale folder name cannot leave a guard with nothing to read.
	/// </remarks>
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
	/// The language packages: the libraries that reference the provider framework, so a new language needs no edit
	/// of a guard. The provider itself is not one.
	/// </summary>
	/// <remarks>
	/// Reading the list fails when the provider project is missing or no library references it.
	/// </remarks>
	internal static IReadOnlyList<ProjectFile> LanguagePackages => s_languagePackages.Value;

	/// <summary>The libraries that declare one flat namespace per package.</summary>
	/// <remarks>
	/// Reading the list fails when a folder it names holds no library.
	/// </remarks>
	internal static IReadOnlyList<ProjectFile> FlatNamespacePackages => s_flatNamespacePackages.Value;

	/// <summary>Reports whether a repository path lies in a package that declares one flat namespace.</summary>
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
			?? throw new InvalidOperationException(
				$"The repository holds no project named '{name}'. If the project was renamed, update the name in the guard."
			);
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
	/// <remarks>
	/// The call fails when a folder is missing or holds no C# file, because a guard that reads it would check nothing.
	/// </remarks>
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
	/// <remarks>
	/// The call fails when the folder is missing or holds no subfolder, because a guard that reads
	/// it would check nothing.
	/// </remarks>
	internal static IReadOnlyList<string> SubfoldersOf(string folder)
	{
		string directory = RepositoryPaths.Below(folder.Split('/'));

		string[] subfolders = Directory.Exists(directory)
			?
			[
				.. Directory
					.EnumerateDirectories(directory)
					.Select(Path.GetFileName)
					.OfType<string>()
					.Where(name => !RepositoryPaths.SkippedFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
					.Order(StringComparer.Ordinal)
					.Select(name => folder + "/" + name),
			]
			: [];

		if (subfolders.Length == 0)
			FailOnStaleFolders([folder], "subfolder");

		return subfolders;
	}

	/// <summary>The public API baselines of the libraries below <c>src</c>, sorted, as absolute paths.</summary>
	/// <remarks>
	/// The call fails when <c>src</c> holds no baseline, because a guard that reads the public surface
	/// would check nothing.
	/// </remarks>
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

	/// <summary>
	/// The qualified name of each public type that the baselines declare, a nested type under its outer type's name,
	/// in baseline order.
	/// </summary>
	/// <remarks>
	/// A baseline line is a type declaration when it is no comment and has neither the <c> -&gt; </c> that closes
	/// a member's signature nor the parenthesis of a method or a constructor. The call fails when the baselines declare
	/// no type.
	/// </remarks>
	internal static IReadOnlyList<string> PublicTypeNames()
	{
		string[] types =
		[
			.. PublicApiBaselines()
				.SelectMany(File.ReadLines)
				.Where(line =>
					line.Length > 0
					&& line[0] != '#'
					&& !line.Contains(" -> ", StringComparison.Ordinal)
					&& !line.Contains('(', StringComparison.Ordinal)
				),
		];

		Assert.IsNotEmpty(types, "The public API baselines declare no type, so the guard that reads them checks nothing.");

		return types;
	}

	private static void FailOnStaleFolders(IReadOnlyList<string> folders, string content)
	{
		Assert.Fail(
			$"These folders are missing or hold no {content}: {string.Join(", ", folders.Select(folder => $"'{folder}'"))}. "
				+ "A guard that reads them checks nothing. "
				+ $"If a folder was renamed, update its name in the guard or in {nameof(RepositoryModel)}."
		);
	}

	/// <summary>
	/// Enumerates files below a folder, leaving out build output, version control, scratch folders and the files that
	/// exist only while a build runs.
	/// </summary>
	internal static IEnumerable<string> EnumerateFiles(string directory, string pattern)
	{
		Stack<string> pending = new();
		pending.Push(directory);

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			foreach (string child in Directory.EnumerateDirectories(current))
			{
				if (!RepositoryPaths.SkippedFolders.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
					pending.Push(child);
			}

			foreach (string file in Directory.EnumerateFiles(current, pattern).Where(file => !RepositoryPaths.IsTransient(file)))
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
