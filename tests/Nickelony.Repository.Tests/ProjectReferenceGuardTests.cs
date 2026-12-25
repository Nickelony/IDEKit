using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A project reference points down the tiers, so a lower package never takes a dependency
/// on a higher one, and the families, the engines and the package references of the libraries stay apart.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class ProjectReferenceGuardTests
{
	private const string DocumentsPackage = "Nickelony.CodeKit.Documents";
	private const string ViewsPackage = "Nickelony.CodeKit.Documents.Views";
	private const string LspProtocolPackage = "Nickelony.Lsp.Protocol";
	private const string LspClientPackage = "Nickelony.Lsp.Client";

	// The one table of allowed references: each library, with the libraries it may reference. A name is written below the Nickelony. prefix,
	// and {Engine} stands for each engine in turn, which is the last segment of an engine package. A reference outside a library's row fails,
	// so a new reference is a decision made here.
	private static readonly (string Library, string[] MayReference)[] s_allowedReferences =
	[
		("CodeKit.Text", ["Toolkit.TextDiff", "Toolkit.TextFiles"]),
		("CodeKit.Text.Roslyn", ["CodeKit.Text"]),

		(
			"CodeKit.Editor",

			[
				"CodeKit.Text",
				"Toolkit.AsyncCoordination",
				"Toolkit.AtomicFiles",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.Localization",
				"Toolkit.TextDiff",
				"Toolkit.TextFiles",
				"Toolkit.FindPattern",
				"Toolkit.WorkspaceState",
			]
		),

		(
			"CodeKit.Editor.Commands",
			["CodeKit.Text", "CodeKit.Editor", "CodeKit.LanguageFeatures", "Toolkit.Commands", "Toolkit.LocalPaths", "Toolkit.TextFiles"]
		),

		("CodeKit.Editor.Tasks", ["CodeKit.Text", "CodeKit.Editor", "Toolkit.LocalPaths", "Toolkit.Tasks"]),
		("CodeKit.LanguageFeatures", ["CodeKit.Text", "Toolkit.ColorSpaces", "Toolkit.LocalPaths"]),

		(
			"CodeKit.LanguageFeatures.Controllers",

			[
				"CodeKit.Text",
				"CodeKit.Editor",
				"CodeKit.LanguageFeatures",
				"Toolkit.FuzzyMatching",
				"Toolkit.QuickPick",
				"Toolkit.Localization",
				"Toolkit.AsyncCoordination",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.TextFiles",
			]
		),

		("CodeKit.Chat", []),
		("CodeKit.Markdown", ["CodeKit.Text", "Toolkit.ColorSpaces", "Toolkit.TextFiles"]),
		("CodeKit.TextMate", ["Toolkit.ColorSpaces"]),
		("CodeKit.ColorThemes", ["CodeKit.TextMate", "Toolkit.ColorSpaces"]),

		(
			"CodeKit.Documents",
			["CodeKit.Text", "Toolkit.AsyncCoordination", "Toolkit.AtomicFiles", "Toolkit.FileWatching", "Toolkit.LocalPaths", "Toolkit.TextFiles"]
		),

		(
			"Toolkit.QuickPick.Files",
			["Toolkit.FileEnumeration", "Toolkit.FileWatching", "Toolkit.QuickPick", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]
		),

		("Toolkit.QuickPick.Commands", ["Toolkit.AsyncCoordination", "Toolkit.Commands", "Toolkit.QuickPick"]),

		(
			"CodeKit.Documents.Views",

			[
				"CodeKit.Text",
				"CodeKit.LanguageFeatures",
				"CodeKit.Documents",
				"Toolkit.AsyncCoordination",
				"Toolkit.Localization",
				"Toolkit.LocalPaths",
				"Toolkit.TextDiff",
				"Toolkit.TextFiles",
				"Toolkit.Undo",
			]
		),

		("Toolkit.EditorGroups", ["Toolkit.AsyncCoordination", "Toolkit.LocalPaths", "Toolkit.Windowing"]),
		("Toolkit.Docking", ["Toolkit.EditorGroups", "Toolkit.AsyncCoordination", "Toolkit.Windowing"]),

		(
			"Toolkit.Docking.Dock.Avalonia",

			[
				"Toolkit.Docking",
				"Toolkit.EditorGroups",
				"Toolkit.AsyncCoordination",
				"Toolkit.Windowing",
				"Toolkit.Windowing.Avalonia",
			]
		),

		(
			"Toolkit.Docking.AvalonDock.Wpf",
			["Toolkit.Docking", "Toolkit.EditorGroups", "Toolkit.AsyncCoordination", "Toolkit.Windowing", "Toolkit.Windowing.Wpf"]
		),

		(
			"CodeKit.Documents.Views.FileOperations",
			["CodeKit.Documents.Views", "Toolkit.FileEnumeration", "Toolkit.FileOperations", "Toolkit.Localization", "Toolkit.LocalPaths"]
		),

		("Toolkit.Subprocess", ["Toolkit.Subprocess.Windows"]),
		("Toolkit.Subprocess.Windows", []),
		("Toolkit.FileAssociation", ["Toolkit.Subprocess"]),
		("Toolkit.NativeIcons", ["Toolkit.AtomicFiles", "Toolkit.Imaging", "Toolkit.Imaging.Bmp", "Toolkit.Imaging.Png", "Toolkit.Subprocess"]),
		("Toolkit.Imaging", []),
		("Toolkit.Imaging.Bmp", ["Toolkit.Imaging"]),
		("Toolkit.Imaging.Pcx", ["Toolkit.Imaging"]),
		("Toolkit.Imaging.Png", ["Toolkit.Imaging"]),
		("Toolkit.Imaging.Psd", ["Toolkit.Imaging"]),
		("Toolkit.Imaging.Tga", ["Toolkit.Imaging"]),
		("Toolkit.Commands", ["Toolkit.AsyncCoordination", "Toolkit.OperationTracking"]),
		("Toolkit.OperationTracking", ["Toolkit.AsyncCoordination"]),
		("Toolkit.Tasks", ["Toolkit.AsyncCoordination", "Toolkit.LocalPaths", "Toolkit.Subprocess"]),
		("Toolkit.Commands.Mcp", ["Toolkit.Commands", "Toolkit.UserPipes"]),
		("Toolkit.Commands.Mcp.Lua", ["Toolkit.Commands", "Toolkit.Commands.Mcp"]),
		("Toolkit.Commands.Surface", ["Toolkit.AsyncCoordination", "Toolkit.Commands"]),
		("Toolkit.Commands.Surface.{Engine}", ["Toolkit.Commands.Surface"]),
		("Toolkit.UserPipes", []),
		("Toolkit.SingleInstance", ["Toolkit.AsyncCoordination", "Toolkit.UserPipes"]),
		("Toolkit.FileEnumeration", ["Toolkit.LocalPaths"]),

		(
			"Toolkit.FileOperations",
			["Toolkit.AsyncCoordination", "Toolkit.AtomicFiles", "Toolkit.FileEnumeration", "Toolkit.Localization", "Toolkit.LocalPaths", "Toolkit.Undo"]
		),

		("Toolkit.ArchiveExtraction", ["Toolkit.AtomicFiles", "Toolkit.LocalPaths"]),
		("Toolkit.RecycleBin", []),
		("Toolkit.FileSearch", ["Toolkit.FileEnumeration", "Toolkit.LocalPaths", "Toolkit.TextFiles", "Toolkit.FindPattern"]),
		("Toolkit.FindPattern", []),
		("Toolkit.FileWatching", ["Toolkit.AsyncCoordination", "Toolkit.AtomicFiles", "Toolkit.LocalPaths"]),

		(
			"CodeKit.Editor.{Engine}",

			[
				"CodeKit.Text",
				"CodeKit.Editor",
				"Toolkit.AsyncCoordination",
				"Toolkit.AsyncCoordination.{Engine}",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.TextDiff",
				"Toolkit.TextFiles",
				"Toolkit.Theming.{Engine}",
			]
		),

		(
			"CodeKit.LanguageFeatures.{Engine}",

			[
				"CodeKit.Text",
				"CodeKit.Editor",
				"CodeKit.Editor.{Engine}",
				"CodeKit.LanguageFeatures",
				"CodeKit.LanguageFeatures.Controllers",
				"CodeKit.TextMate",
				"CodeKit.ColorThemes",
				"Toolkit.AsyncCoordination",
				"Toolkit.AsyncCoordination.{Engine}",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.Theming.{Engine}",
			]
		),

		(
			"CodeKit.Markdown.{Engine}",
			["CodeKit.Text", "CodeKit.Editor.{Engine}", "CodeKit.Markdown", "Toolkit.ColorSpaces", "Toolkit.Theming.Avalonia"]
		),

		(
			"CodeKit.Chat.{Engine}",
			["CodeKit.Chat", "CodeKit.Markdown", "CodeKit.Markdown.{Engine}", "Toolkit.Theming.Avalonia"]
		),

		(
			"CodeKit.TextMate.{Engine}",
			["CodeKit.Editor", "CodeKit.Editor.{Engine}", "CodeKit.Text", "CodeKit.TextMate", "Toolkit.AsyncCoordination.{Engine}", "Toolkit.ColorSpaces"]
		),

		(
			"CodeKit.Documents.Views.{Engine}",

			[
				"CodeKit.Editor",
				"CodeKit.Editor.{Engine}",
				"CodeKit.Documents.Views",
				"Toolkit.AsyncCoordination",
				"Toolkit.AsyncCoordination.{Engine}",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.TextDiff",
				"Toolkit.Theming.{Engine}",
				"Toolkit.Undo",
			]
		),

		("Toolkit.KeyBindings", ["Toolkit.AsyncCoordination"]),
		("Toolkit.KeyBindings.{Engine}", ["Toolkit.KeyBindings"]),
		("Toolkit.FuzzyMatching", []),
		("Toolkit.ColorSpaces", []),
		("Toolkit.QuickPick", ["Toolkit.FuzzyMatching", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),
		("Toolkit.QuickPick.{Engine}", ["Toolkit.QuickPick", "Toolkit.FuzzyMatching", "Toolkit.AsyncCoordination", "Toolkit.Theming.{Engine}"]),
		("Toolkit.AsyncCoordination", []),
		("Toolkit.AsyncCoordination.{Engine}", ["Toolkit.AsyncCoordination"]),
		("Toolkit.DragAndDrop", ["Toolkit.Localization"]),
		("Toolkit.TreeList", ["Toolkit.AsyncCoordination", "Toolkit.DragAndDrop", "Toolkit.FuzzyMatching"]),
		("Toolkit.DragAndDrop.{Engine}", ["Toolkit.DragAndDrop", "Toolkit.Theming.Avalonia"]),

		(
			"Toolkit.TreeList.{Engine}",
			["Toolkit.TreeList", "Toolkit.FuzzyMatching", "Toolkit.DragAndDrop", "Toolkit.DragAndDrop.{Engine}", "Toolkit.Theming.{Engine}"]
		),

		(
			"Toolkit.TreeList.Files",

			[
				"Toolkit.TreeList",
				"Toolkit.DragAndDrop",
				"Toolkit.FileEnumeration",
				"Toolkit.FileOperations",
				"Toolkit.FileWatching",
				"Toolkit.LocalPaths",
			]
		),

		("Toolkit.Theming", []),
		("Toolkit.Theming.{Engine}", []),
		("Toolkit.Undo", ["Toolkit.AsyncCoordination"]),
		("Toolkit.Undo.Commands", ["Toolkit.AsyncCoordination", "Toolkit.Commands", "Toolkit.Undo"]),
		("Toolkit.Windowing", []),
		("Toolkit.Windowing.{Engine}", ["Toolkit.Windowing"]),
		("Toolkit.Windowing.OperationTracking", ["Toolkit.Windowing", "Toolkit.OperationTracking", "Toolkit.AsyncCoordination"]),
		("Toolkit.ColorPicker", ["Toolkit.ColorSpaces"]),
		("Toolkit.ColorPicker.{Engine}", ["Toolkit.ColorPicker", "Toolkit.ColorSpaces", "Toolkit.Theming.{Engine}"]),
		("Toolkit.Modal", []),
		("Toolkit.Modal.{Engine}", ["Toolkit.Modal", "Toolkit.Windowing", "Toolkit.Windowing.{Engine}", "Toolkit.Theming.{Engine}"]),
		("Toolkit.Dialogs", ["Toolkit.Modal", "Toolkit.Windowing"]),
		("Toolkit.Dialogs.{Engine}", ["Toolkit.Dialogs", "Toolkit.Modal", "Toolkit.Modal.{Engine}", "Toolkit.Theming.{Engine}"]),
		("Toolkit.MessageBox", ["Toolkit.Modal"]),

		(
			"Toolkit.MessageBox.{Engine}",
			["Toolkit.MessageBox", "Toolkit.Modal", "Toolkit.Modal.{Engine}", "Toolkit.SpacedPanels.Wpf", "Toolkit.Theming.{Engine}"]
		),

		("Toolkit.SpacedPanels.Wpf", []),
		("Toolkit.NumericUpDown.Wpf", ["Toolkit.Theming.Wpf"]),
		("Toolkit.Localization", []),
		("Toolkit.Localization.{Engine}", ["Toolkit.Localization"]),
		("Toolkit.Settings", ["Toolkit.AsyncCoordination", "Toolkit.AtomicFiles", "Toolkit.LocalPaths"]),
		("Toolkit.Settings.KeyBindings", ["Toolkit.Settings", "Toolkit.KeyBindings"]),
		("Toolkit.Settings.QuickPick", ["Toolkit.Settings", "Toolkit.QuickPick"]),
		("Toolkit.LocalPaths", []),
		("Toolkit.AtomicFiles", []),
		("Toolkit.TextFiles", []),
		("Toolkit.EditorConfig", ["Toolkit.TextFiles"]),
		("Toolkit.TextDiff", []),
		("Toolkit.WorkspaceState", ["Toolkit.AtomicFiles", "Toolkit.LocalPaths"]),
		("Lsp.Protocol", []),
		("Lsp.Provider.Abstractions", ["CodeKit.LanguageFeatures", "CodeKit.Text", "Toolkit.LocalPaths"]),
		("Lsp.Client", ["Lsp.Protocol", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths", "Toolkit.Subprocess"]),

		(
			"Lsp.Provider",

			[
				"Lsp.Provider.Abstractions",
				"Lsp.Client",
				"Lsp.Protocol",
				"CodeKit.Text",
				"Toolkit.FileWatching",
				"Toolkit.FileEnumeration",
				"CodeKit.LanguageFeatures",
				"Toolkit.AsyncCoordination",
				"Toolkit.ColorSpaces",
				"Toolkit.LocalPaths",
				"Toolkit.TextFiles",
			]
		),
	];

	// A language package is a library that references the provider framework, so it has no row of its own.
	private static readonly string[] s_languagePackageMayReference =
	[
		"Lsp.Provider.Abstractions",
		"Lsp.Client",
		"Lsp.Provider",
		"CodeKit.Text",
		"Toolkit.FileWatching",
		"CodeKit.LanguageFeatures",
		"Toolkit.LocalPaths",
		"Toolkit.TextFiles",
	];

	[TestMethod]
	public void EveryReferenceIsInTheAllowedTable()
	{
		List<string> violations = [];

		foreach ((string library, string[] mayReference) in ExpandedRows())
		{
			foreach (string name in mayReference.Prepend(library).Where(name => !RepositoryModel.HasProject(name)).Distinct(StringComparer.Ordinal))
				violations.Add($"The allowed-reference row of '{library}' names '{name}', which is no project. Fix or delete the row.");
		}

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			string[]? allowed = AllowedReferences(project);

			if (allowed is null)
			{
				violations.Add(
					$"{project.RelativePath}: this library has no row in the allowed references and references no provider framework. Add its row to {nameof(ProjectReferenceGuardTests)}."
				);

				continue;
			}

			foreach (string reference in project.ProjectReferences.Except(allowed, StringComparer.Ordinal))
			{
				violations.Add(
					$"{project.RelativePath}: references '{reference}', which its row does not allow. It may reference: {(allowed.Length == 0 ? "nothing" : string.Join(", ", allowed))}."
				);
			}
		}

		string message = "Project references leave the allowed table:" + Environment.NewLine + string.Join(Environment.NewLine, violations);

		Assert.IsEmpty(
			violations,
			message + Environment.NewLine + "A reference points only down; remove it or move the type it reaches into the lower package."
		);
	}

	[TestMethod]
	public void AToolkitPackageReferencesNoCodeKitOrLspPackage()
	{
		AssertNoReferencesFrom(
			"Toolkit",
			forbidden: ["CodeKit", "Lsp"],
			"A Toolkit package serves an application with no code editor and no language server."
		);
	}

	[TestMethod]
	public void ACodeKitPackageReferencesNoLspPackage()
	{
		AssertNoReferencesFrom(
			"CodeKit",
			forbidden: ["Lsp"],
			"A CodeKit package is useful without a language server, which a host adds through the provider."
		);
	}

	[TestMethod]
	public void TheCommandsAndKeyBindingsPackagesReachEachOtherInNeitherDirection()
	{
		const string commandsGroup = "Nickelony.Toolkit.Commands";
		const string commandPalette = "Nickelony.Toolkit.QuickPick.Commands";
		const string keyBindingsGroup = "Nickelony.Toolkit.KeyBindings";

		// The palette runs commands, so it sits on the commands side of the line: a host connects it to the key bindings by a delegate.
		ProjectFile[] commands =
		[
			.. RepositoryModel.SourceProjects.Where(project => IsFamily(project.Name, commandsGroup) || IsFamily(project.Name, commandPalette)),
		];

		ProjectFile[] keyBindings = [.. RepositoryModel.SourceProjects.Where(project => IsFamily(project.Name, keyBindingsGroup))];

		Assert.IsNotEmpty(commands, $"No library belongs to the {commandsGroup} group, so the guard checks nothing.");

		Assert.Contains(
			commandPalette,
			commands.Select(project => project.Name),
			$"{commandPalette} is no library, so the guard does not read the palette."
		);

		Assert.IsNotEmpty(keyBindings, $"No library belongs to the {keyBindingsGroup} group, so the guard checks nothing.");

		Assert.Contains(
			"Nickelony.Toolkit.AsyncCoordination",
			ProjectGraph.ClosureOf(commandsGroup),
			$"The closure of {commandsGroup} lacks the leaf it builds on, so the walk over the references checks nothing."
		);

		List<string> violations =
		[
			.. commands.SelectMany(project =>
				ProjectGraph
					.ClosureOf(project.Name)
					.Where(reference => IsFamily(reference, keyBindingsGroup))
					.Order(StringComparer.Ordinal)
					.Select(reference => $"{project.Name}: reaches '{reference}'.")
			),

			.. keyBindings.SelectMany(project =>
				ProjectGraph
					.ClosureOf(project.Name)
					.Where(reference => IsFamily(reference, commandsGroup) || IsFamily(reference, commandPalette))
					.Order(StringComparer.Ordinal)
					.Select(reference => $"{project.Name}: reaches '{reference}'.")
			),
		];

		Assert.IsEmpty(
			violations,

			"References between the command and key-binding packages:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "Agents and scripts have no keyboard, and a host may run commands of its own, so neither package takes the other. The host connects them through the delegates of the key dispatcher."
		);
	}

	[TestMethod]
	public void OnlyTheCommandsPackageReferencesSystemTextJson()
	{
		const string commandsPackage = "Nickelony.Toolkit.Commands";

		ProjectFile commands = RepositoryModel.Project(commandsPackage);

		Assert.IsTrue(
			References(commands, "System.Text.Json"),
			$"{commands.RelativePath} no longer references System.Text.Json, so this guard checks nothing. Rewrite it or delete it."
		);

		string[] violations =
		[
			.. RepositoryModel
				.SourceProjects.Where(project => project.Name != commandsPackage && References(project, "System.Text.Json"))
				.Select(project => $"{project.RelativePath}: references System.Text.Json."),
		];

		Assert.IsEmpty(
			violations,

			"System.Text.Json references outside the commands package:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "The runtime of net8.0 lacks the schema exporter, so a host gets the package through the commands package alone, and the central version of Directory.Packages.props reaches no other package."
		);
	}

	[TestMethod]
	public void OnlyTheAgentBridgeAndTheProjectsThatReferenceItTurnCentralPinningOff()
	{
		const string bridgePackage = "Nickelony.Toolkit.Commands.Mcp";
		const string pinning = "CentralPackageTransitivePinningEnabled";

		ProjectFile[] changed = [.. RepositoryModel.Projects.Where(project => project.Document.Descendants(pinning).Any())];

		Assert.Contains(
			bridgePackage,
			changed.Select(project => project.Name),
			$"{bridgePackage} no longer changes transitive pinning, so this guard checks nothing. Rewrite it or delete it."
		);

		var packages = XDocument.Load(RepositoryPaths.Below("Directory.Packages.props"));

		Assert.IsTrue(
			packages.Descendants(pinning).Any(element => element.Value.Trim() == "true"),
			"Directory.Packages.props no longer turns transitive pinning on, so there is nothing to turn off."
		);

		List<string> violations =
		[
			.. changed
				.Where(project =>
					project.Name != bridgePackage && !project.IsBenchmarkProject && !ProjectGraph.ClosureOf(project.Name).Contains(bridgePackage)
				)
				.Select(project => $"{project.RelativePath}: sets {pinning} and does not reference {bridgePackage}."),

			.. changed
				.Where(project => project.Document.Descendants(pinning).Any(element => element.Value.Trim() != "false"))
				.Select(project => $"{project.RelativePath}: sets {pinning} to a value other than false."),

			.. RepositoryModel
				.Projects.Where(project => ProjectGraph.ClosureOf(project.Name).Contains(bridgePackage) && !changed.Contains(project))
				.Select(project => $"{project.RelativePath}: references {bridgePackage} and leaves {pinning} on, which fails its restore."),
		];

		Assert.IsEmpty(
			violations,

			"Transitive pinning outside the agent bridge:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "The MCP SDK needs a newer logging abstraction than the central pin holds. Only the bridge, its hosts and the benchmark project turn pinning off, so the pins keep holding every other package."
		);
	}

	[TestMethod]
	public void TheClosureOfTheProtocolAndClientPackagesHoldsNoCodeKitPackage()
	{
		List<string> violations = [];

		Assert.Contains(
			LspProtocolPackage,
			ProjectGraph.ClosureOf(LspClientPackage),
			$"The closure of {LspClientPackage} lacks {LspProtocolPackage}, so the walk over the references checks nothing."
		);

		foreach (string name in new[] { LspProtocolPackage, LspClientPackage })
		{
			foreach (
				string reference in ProjectGraph.ClosureOf(name).Where(reference => IsOfFamily(reference, "CodeKit")).Order(StringComparer.Ordinal)
			)
			{
				violations.Add($"{name}: reaches '{reference}' through its references.");
			}
		}

		Assert.IsEmpty(
			violations,

			"CodeKit packages in the closure of the protocol and client packages:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "A host takes the language-server client with no code editor, so neither package reaches a CodeKit package."
		);
	}

	[TestMethod]
	public void TheCommandsOnlyHostReferencesOnlyTheCommandPaletteFamilies()
	{
		const string project = "Nickelony.Toolkit.QuickPick.CommandsOnly.Tests";

		ProjectFile host = RepositoryModel.Project(project);

		string[] outsiders =
		[
			.. host.ProjectReferences.Where(reference =>
				reference != "Nickelony.Toolkit.FuzzyMatching"
				&& reference != "Nickelony.Toolkit.Commands"
				&& !reference.StartsWith("Nickelony.Toolkit.QuickPick", StringComparison.Ordinal)
				&& !reference.StartsWith("Nickelony.Toolkit.KeyBindings", StringComparison.Ordinal)
			),
		];

		Assert.IsNotEmpty(host.ProjectReferences, "The commands-only host references no project, so it exercises nothing.");

		foreach (
			string required in new[] { "Nickelony.Toolkit.QuickPick.Commands", "Nickelony.Toolkit.KeyBindings", "Nickelony.Toolkit.QuickPick.Wpf" }
		)
		{
			Assert.Contains(
				required,
				host.ProjectReferences,
				$"{host.RelativePath} proves the command palette of the guides, which lists a command catalog, shows the shortcuts of the key bindings and sits in a window, so it references {required}."
			);
		}

		Assert.IsEmpty(
			outsiders,

			$"{host.RelativePath} proves that a host takes the command palette, the commands and the key bindings without a CodeKit package, so it may reference only the quick-pick packages, the commands package, the key-binding packages and the matcher, and it references: "
				+ string.Join(", ", outsiders)
		);

		string[] reached =
		[
			.. ProjectGraph
				.ClosureOf(project)
				.Where(reference => IsOfFamily(reference, "CodeKit") || IsOfFamily(reference, "Lsp"))
				.Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(
			reached,

			$"{project} proves that a host runs the command palette with no CodeKit and no Lsp assembly loaded, and it reaches: "
				+ string.Join(", ", reached)
		);
	}

	[TestMethod]
	public void TheClosureOfTheFileListTestsHoldsNoCodeKitPackage()
	{
		const string project = "Nickelony.Toolkit.QuickPick.Files.Tests";

		Assert.Contains(
			"Nickelony.Toolkit.QuickPick.Files",
			ProjectGraph.ClosureOf(project),
			$"The closure of {project} lacks the file list, so the walk over the references checks nothing."
		);

		string[] codeKit = [.. ProjectGraph.ClosureOf(project).Where(reference => IsOfFamily(reference, "CodeKit")).Order(StringComparer.Ordinal)];

		Assert.IsEmpty(
			codeKit,

			$"{project} proves that a host runs the file list with no CodeKit assembly loaded, so it references no CodeKit package, and it reaches: "
				+ string.Join(", ", codeKit)
		);
	}

	[TestMethod]
	public void OnlyTheViewsPackageMayReferenceTheDocumentsPackage()
	{
		List<string> violations =
		[
			.. RepositoryModel
				.SourceProjects.Where(project =>
					project.Name != ViewsPackage && project.ProjectReferences.Contains(DocumentsPackage, StringComparer.Ordinal)
				)
				.Select(project => $"{project.RelativePath}: references {DocumentsPackage}, and only {ViewsPackage} may."),
		];

		Assert.IsEmpty(
			violations,

			"Documents references:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ $"An editor binding takes no document store, so the engine-free DocumentTextViewBase of {ViewsPackage} connects an editor to it and the host derives the view class."
		);
	}

	[TestMethod]
	public void NoProjectReferencesAProjectOfAnUnrelatedFamily()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			string? engine = ProjectGraph.EngineSegment(project.Name);

			foreach (string reference in project.ProjectReferences)
			{
				if (engine is not null && ProjectGraph.EngineSegment(reference) is { } referenced && referenced != engine)
				{
					violations.Add(
						$"{project.RelativePath}: references '{reference}', yet a project of one engine takes that engine only, never both. Share the code through a package both reference, or a linked source file."
					);
				}
			}

			foreach ((string first, string second, string reason) in UnrelatedFamilies())
			{
				foreach (string reference in project.ProjectReferences)
				{
					if (
						(IsFamily(project.Name, first) && IsFamily(reference, second))
						|| (IsFamily(project.Name, second) && IsFamily(reference, first))
					)
					{
						violations.Add(
							$"{project.RelativePath}: references '{reference}', yet {reason}. Share the code through a package both reference, or a linked source file."
						);
					}
				}
			}
		}

		Assert.IsEmpty(violations, "References between unrelated families:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>
	/// Reports whether a project name lies in a family, which is the segment that follows <c>Nickelony.</c>.
	/// </summary>
	private static bool IsOfFamily(string projectName, string family) =>
		projectName.StartsWith($"{ProjectGraph.Prefix}{family}.", StringComparison.Ordinal);

	/// <summary>Fails when a library of one family references a project of a family it may not take.</summary>
	private static void AssertNoReferencesFrom(string family, string[] forbidden, string reason)
	{
		ProjectFile[] members = [.. RepositoryModel.SourceProjects.Where(project => IsOfFamily(project.Name, family))];

		Assert.IsNotEmpty(members, $"No library belongs to the {family} family, so the guard checks nothing.");

		List<string> violations =
		[
			.. members.SelectMany(project =>
				project
					.ProjectReferences.Where(reference => forbidden.Any(other => IsOfFamily(reference, other)))
					.Select(reference => $"{project.RelativePath}: references '{reference}'.")
			),
		];

		Assert.IsEmpty(
			violations,

			$"{family} references that cross a family rule:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ reason
		);
	}

	/// <summary>Reports whether a project file declares a package reference to a NuGet package.</summary>
	private static bool References(ProjectFile project, string package) =>
		project.Document.Descendants("PackageReference").Any(reference => (string?)reference.Attribute("Include") == package);

	/// <summary>
	/// Reports whether a project is the package that a prefix names or one of its sub-packages or test projects.
	/// </summary>
	private static bool IsFamily(string projectName, string prefix) =>
		projectName == prefix || projectName.StartsWith(prefix + ".", StringComparison.Ordinal);

	/// <summary>
	/// The families that never reference each other: every pair of language packages, derived from the references.
	/// </summary>
	private static List<(string First, string Second, string Reason)> UnrelatedFamilies()
	{
		List<(string First, string Second, string Reason)> families = [];
		ProjectFile[] languages = [.. RepositoryModel.LanguagePackages];

		for (int first = 0; first < languages.Length; first++)
		{
			for (int second = first + 1; second < languages.Length; second++)
			{
				families.Add(
					(
						languages[first].Name,
						languages[second].Name,
						"a language package builds on the provider framework, never on another language package"
					)
				);
			}
		}

		return families;
	}

	/// <summary>The rows of the allowed table with the engine placeholder expanded and the prefix restored.</summary>
	private static IEnumerable<(string Library, string[] MayReference)> ExpandedRows()
	{
		foreach ((string library, string[] mayReference) in s_allowedReferences)
		{
			foreach (
				string engine in library.Contains(ProjectGraph.EnginePlaceholder, StringComparison.Ordinal) ? ProjectGraph.Engines : [string.Empty]
			)
			{
				yield return (
					ProjectGraph.Prefix + library.Replace(ProjectGraph.EnginePlaceholder, engine, StringComparison.Ordinal),

					[
						.. mayReference.Select(name =>
							ProjectGraph.Prefix + name.Replace(ProjectGraph.EnginePlaceholder, engine, StringComparison.Ordinal)
						),
					]
				);
			}
		}
	}

	/// <summary>
	/// The libraries a project may reference, or <see langword="null"/> when it has no row and is no language package.
	/// </summary>
	private static string[]? AllowedReferences(ProjectFile project)
	{
		foreach ((string library, string[] mayReference) in ExpandedRows())
		{
			if (library == project.Name)
				return mayReference;
		}

		return RepositoryModel.LanguagePackages.Any(language => language.Name == project.Name)
			? [.. s_languagePackageMayReference.Select(name => ProjectGraph.Prefix + name)]
			: null;
	}
}
