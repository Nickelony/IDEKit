using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A project reference points down the tiers, so a lower package never takes a dependency on a higher one, and the package lists
/// of <c>Directory.Build.targets</c> and the names a library sets agree with the project set that the reference rules read.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class ProjectReferenceGuardTests
{
	private const string DocumentsPackage = "Nickelony.CodeKit.Documents";
	private const string ViewsPackage = "Nickelony.CodeKit.Documents.Views";
	private const string LspProtocolPackage = "Nickelony.Lsp.Protocol";
	private const string LspClientPackage = "Nickelony.Lsp.Client";

	private enum Engine
	{
		None,
		Wpf,
		Avalonia,
	}

	private const string Guard = nameof(ProjectReferenceGuardTests);
	private const string Prefix = "Nickelony.";
	private const string EnginePlaceholder = "{Engine}";
	private const string ImportMapHeading = "## Packages and imports by feature";

	// A namespace that holds a public type and that no row of the import map names, because no host imports it.
	private static readonly AllowList s_unimportedNamespaces = new("unimported namespaces");

	private static readonly string[] s_engines = ["Wpf", "Avalonia"];

	// The one table of allowed references: each library, with the libraries it may reference. A name is written below the Nickelony. prefix,
	// and {Engine} stands for each engine in turn, which is the last segment of an engine package. A reference outside a library's row fails,
	// so a new reference is a decision made here.
	private static readonly (string Library, string[] MayReference)[] s_allowedReferences =
	[
		("CodeKit.Text", []),
		("CodeKit.Editor", ["CodeKit.Text"]),
		("CodeKit.LanguageFeatures", ["CodeKit.Text"]),
		(
			"CodeKit.LanguageFeatures.Controllers",
			["CodeKit.Text", "CodeKit.Editor", "CodeKit.LanguageFeatures", "Toolkit.FuzzyMatching", "Toolkit.QuickPick", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]
		),
		("CodeKit.Markdown", ["CodeKit.Text", "CodeKit.Editor"]),
		("CodeKit.TextMate", ["CodeKit.Editor"]),
		("CodeKit.Documents", ["CodeKit.Text", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),
		("Toolkit.QuickPick.Files", ["Toolkit.FileWatching", "Toolkit.QuickPick", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),
		("Toolkit.QuickPick.Commands", ["Toolkit.Commands", "Toolkit.QuickPick"]),
		("CodeKit.Documents.Views", ["CodeKit.Text", "CodeKit.LanguageFeatures", "CodeKit.Documents", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),
		("Toolkit.Subprocess", []),
		("Toolkit.Commands", ["Toolkit.AsyncCoordination"]),
		("Toolkit.Commands.Mcp", ["Toolkit.Commands"]),
		("Toolkit.FileWatching", ["Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),
		("CodeKit.Editor.{Engine}", ["CodeKit.Text", "CodeKit.Editor"]),

		(
			"CodeKit.LanguageFeatures.{Engine}",
			["CodeKit.Text", "CodeKit.Editor", "CodeKit.Editor.{Engine}", "CodeKit.LanguageFeatures", "CodeKit.LanguageFeatures.Controllers", "Toolkit.AsyncCoordination", "Toolkit.AsyncCoordination.{Engine}"]
		),

		("CodeKit.Markdown.{Engine}", ["CodeKit.Text", "CodeKit.Editor", "CodeKit.Editor.{Engine}", "CodeKit.Markdown"]),
		("CodeKit.TextMate.{Engine}", ["CodeKit.Editor.{Engine}", "CodeKit.TextMate", "Toolkit.AsyncCoordination.{Engine}"]),
		("Toolkit.KeyBindings", []),
		("Toolkit.KeyBindings.{Engine}", ["Toolkit.KeyBindings"]),
		("Toolkit.FuzzyMatching", []),
		("Toolkit.QuickPick", ["Toolkit.FuzzyMatching", "Toolkit.AsyncCoordination"]),
		("Toolkit.QuickPick.{Engine}", ["Toolkit.QuickPick", "Toolkit.FuzzyMatching"]),
		("Toolkit.AsyncCoordination", []),
		("Toolkit.AsyncCoordination.{Engine}", ["Toolkit.AsyncCoordination"]),
		("Toolkit.LocalPaths", []),
		("Lsp.Protocol", []),
		("Lsp.Provider.Abstractions", ["CodeKit.LanguageFeatures"]),
		("Lsp.Client", ["Lsp.Protocol", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]),

		(
			"Lsp.Provider",
			["Lsp.Provider.Abstractions", "Lsp.Client", "Lsp.Protocol", "CodeKit.Text", "Toolkit.FileWatching", "CodeKit.LanguageFeatures", "Toolkit.AsyncCoordination", "Toolkit.LocalPaths"]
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
	];



	// The property of Directory.Build.targets that lists the libraries of each engine.
	private static readonly (string Property, Engine Engine)[] s_packageLists =
	[
		("HostAgnosticPackageNames", Engine.None),
		("WpfTypedPackageNames", Engine.Wpf),
		("AvaloniaTypedPackageNames", Engine.Avalonia),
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
	public void AToolkitPackageReferencesNoCodeKitOrLspPackage() =>
		AssertNoReferencesFrom("Toolkit", forbidden: ["CodeKit", "Lsp"], "A Toolkit package serves an application with no code editor and no language server.");

	[TestMethod]
	public void ACodeKitPackageReferencesNoLspPackage() =>
		AssertNoReferencesFrom("CodeKit", forbidden: ["Lsp"], "A CodeKit package is useful without a language server, which a host adds through the provider.");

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
		Assert.Contains(commandPalette, commands.Select(project => project.Name), $"{commandPalette} is no library, so the guard does not read the palette.");
		Assert.IsNotEmpty(keyBindings, $"No library belongs to the {keyBindingsGroup} group, so the guard checks nothing.");

		Assert.Contains(
			"Nickelony.Toolkit.AsyncCoordination",
			ClosureOf(commandsGroup),
			$"The closure of {commandsGroup} lacks the leaf it builds on, so the walk over the references checks nothing."
		);

		List<string> violations =
		[
			.. commands.SelectMany(project =>
				ClosureOf(project.Name)
					.Where(reference => IsFamily(reference, keyBindingsGroup))
					.Order(StringComparer.Ordinal)
					.Select(reference => $"{project.Name}: reaches '{reference}'.")
			),

			.. keyBindings.SelectMany(project =>
				ClosureOf(project.Name)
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

		Assert.Contains(bridgePackage, changed.Select(project => project.Name), $"{bridgePackage} no longer changes transitive pinning, so this guard checks nothing. Rewrite it or delete it.");

		var packages = XDocument.Load(RepositoryPaths.Below("Directory.Packages.props"));

		Assert.IsTrue(
			packages.Descendants(pinning).Any(element => element.Value.Trim() == "true"),
			"Directory.Packages.props no longer turns transitive pinning on, so there is nothing to turn off."
		);

		List<string> violations =
		[
			.. changed
				.Where(project => project.Name != bridgePackage && !ClosureOf(project.Name).Contains(bridgePackage))
				.Select(project => $"{project.RelativePath}: sets {pinning} and does not reference {bridgePackage}."),

			.. changed
				.Where(project => project.Document.Descendants(pinning).Any(element => element.Value.Trim() != "false"))
				.Select(project => $"{project.RelativePath}: sets {pinning} to a value other than false."),

			.. RepositoryModel
				.Projects.Where(project => ClosureOf(project.Name).Contains(bridgePackage) && !changed.Contains(project))
				.Select(project => $"{project.RelativePath}: references {bridgePackage} and leaves {pinning} on, which fails its restore."),
		];

		Assert.IsEmpty(
			violations,

			"Transitive pinning outside the agent bridge:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "The MCP SDK needs a newer logging abstraction than the central pin holds. Only the bridge and its hosts turn pinning off, so the pins keep holding every other package."
		);
	}

	[TestMethod]
	public void TheClosureOfTheProtocolAndClientPackagesHoldsNoCodeKitPackage()
	{
		List<string> violations = [];

		Assert.Contains(
			LspProtocolPackage,
			ClosureOf(LspClientPackage),
			$"The closure of {LspClientPackage} lacks {LspProtocolPackage}, so the walk over the references checks nothing."
		);

		foreach (string name in new[] { LspProtocolPackage, LspClientPackage })
		{
			foreach (string reference in ClosureOf(name).Where(reference => IsOfFamily(reference, "CodeKit")).Order(StringComparer.Ordinal))
				violations.Add($"{name}: reaches '{reference}' through its references.");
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

		foreach (string required in new[] { "Nickelony.Toolkit.QuickPick.Commands", "Nickelony.Toolkit.KeyBindings", "Nickelony.Toolkit.QuickPick.Wpf" })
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

		string[] reached = [.. ClosureOf(project).Where(reference => IsOfFamily(reference, "CodeKit") || IsOfFamily(reference, "Lsp")).Order(StringComparer.Ordinal)];

		Assert.IsEmpty(
			reached,
			$"{project} proves that a host runs the command palette with no CodeKit and no Lsp assembly loaded, and it reaches: " + string.Join(", ", reached)
		);
	}
	[TestMethod]
	public void TheClosureOfTheFileListTestsHoldsNoCodeKitPackage()
	{
		const string project = "Nickelony.Toolkit.QuickPick.Files.Tests";

		Assert.Contains(
			"Nickelony.Toolkit.QuickPick.Files",
			ClosureOf(project),
			$"The closure of {project} lacks the file list, so the walk over the references checks nothing."
		);

		string[] codeKit = [.. ClosureOf(project).Where(reference => IsOfFamily(reference, "CodeKit")).Order(StringComparer.Ordinal)];

		Assert.IsEmpty(
			codeKit,

			$"{project} proves that a host runs the file list with no CodeKit assembly loaded, so it references no CodeKit package, and it reaches: "
				+ string.Join(", ", codeKit)
		);
	}

	[TestMethod]
	public void TheReadmeDiagramListsTheReferencesOfEveryLibrary()
	{
		string[] lines = ReadFence(File.ReadAllText(RepositoryPaths.Below("README.md")), "### Dependency diagram");
		Dictionary<string, string[]> diagram = new(StringComparer.Ordinal);

		foreach (string line in lines)
		{
			Match row = DiagramRow().Match(line);

			if (!row.Success)
				continue;

			string text = row.Groups["rest"].Value.Trim();

			string[] tokens = text.StartsWith("->", StringComparison.Ordinal)
				? [.. text[2..].Split(',', StringSplitOptions.TrimEntries).Select(item => DiagramToken().Match(item).Value)]
				: [];

			foreach (string engine in row.Groups["name"].Value.Contains("<Engine>", StringComparison.Ordinal) ? s_engines : [string.Empty])
			{
				string name = row.Groups["name"].Value.Replace("<Engine>", engine, StringComparison.Ordinal);
				diagram[name] = [.. tokens.Select(token => token.Replace("<Engine>", engine, StringComparison.Ordinal))];
			}
		}

		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			string name = project.Name[Prefix.Length..];

			if (!diagram.TryGetValue(name, out string[]? listed))
			{
				violations.Add($"The README diagram has no line for '{project.Name}'.");
				continue;
			}

			HashSet<string> declared = [.. listed.Select(ResolveDiagramName).OfType<string>()];
			HashSet<string> actual = new(project.ProjectReferences, StringComparer.Ordinal);

			if (!declared.SetEquals(actual))
			{
				violations.Add(
					$"{project.Name}: the README diagram lists [{string.Join(", ", declared.Order(StringComparer.Ordinal))}], and the project file references [{string.Join(", ", actual.Order(StringComparer.Ordinal))}]."
				);
			}
		}

		Assert.IsEmpty(
			violations,
			"The README dependency diagram differs from the project files:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void TheImportMapNamesRealPackagesAndNamespaces()
	{
		List<string> violations = [];

		string[] rows = ImportMapRows();

		Assert.IsNotEmpty(rows, "docs/ConsumerIntegration.md holds no import map, so this guard checks nothing.");

		HashSet<string> declaredNamespaces = [.. RepositoryModel.SourceProjects.SelectMany(RepositoryModel.DeclaredNamespaces)];
		HashSet<string> mapped = new(StringComparer.Ordinal);

		foreach (string row in rows)
		{
			string[] cells = row.Split('|', StringSplitOptions.TrimEntries);

			foreach (string package in ExpandEngines(BacktickTokens(cells[2])))
			{
				mapped.Add(package);

				if (!RepositoryModel.HasProject(package))
					violations.Add($"The import map names the package '{package}', which is no project.");
			}

			foreach (string name in ExpandEngines(BacktickTokens(cells[3])).Where(name => !declaredNamespaces.Contains(name)))
				violations.Add($"The import map names the namespace '{name}', which no library declares.");
		}

		foreach (ProjectFile library in RepositoryModel.SourceProjects.Where(library => !mapped.Contains(library.Name)))
			violations.Add($"The import map lists no row for the library '{library.Name}'.");

		Assert.IsEmpty(
			violations,
			"docs/ConsumerIntegration.md differs from the repository:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void TheHostRowsOfTheImportMapNameExactlyWhatNuGetBringsWithTheirPackages()
	{
		const string Marker = "NuGet brings";
		List<string> violations = [];
		int hostRows = 0;

		foreach (string row in ImportMapRows())
		{
			string packages = row.Split('|', StringSplitOptions.TrimEntries)[2];
			int marker = packages.IndexOf(Marker, StringComparison.Ordinal);

			if (marker < 0)
				continue;

			hostRows++;

			foreach (string engine in packages.Contains(EnginePlaceholder, StringComparison.Ordinal) ? s_engines : [string.Empty])
			{
				string[] referenced =
				[
					.. BacktickTokens(packages[..marker]).Select(name => name.Replace(EnginePlaceholder, engine, StringComparison.Ordinal)),
				];

				HashSet<string> listed =
				[
					.. BacktickTokens(packages[marker..]).Select(name => name.Replace(EnginePlaceholder, engine, StringComparison.Ordinal)),
				];

				HashSet<string> brought = [.. referenced.SelectMany(ClosureOf)];
				brought.ExceptWith(referenced);

				if (!listed.SetEquals(brought))
				{
					violations.Add(
						$"'{string.Join(", ", referenced)}': the row lists [{string.Join(", ", listed.Order(StringComparer.Ordinal))}] after '{Marker}', and the references bring [{string.Join(", ", brought.Order(StringComparer.Ordinal))}]."
					);
				}
			}
		}

		Assert.IsGreaterThan(0, hostRows, $"No row of the import map says '{Marker}', so no common host names what its packages bring.");

		Assert.IsEmpty(
			violations,
			"Host rows of docs/ConsumerIntegration.md differ from the project references:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void TheImportMapNamesEveryNamespaceThatHoldsAPublicType()
	{
		string map = ReadImportMap();
		int end = map.IndexOf("\n## ", 1, StringComparison.Ordinal);

		if (end >= 0)
			map = map[..end];

		HashSet<string> mapped = new(
			map.Split('\n')
				.Where(line => line.StartsWith("| ", StringComparison.Ordinal))
				.SelectMany(line => ExpandEngines(BacktickTokens(line.Split('|', StringSplitOptions.TrimEntries)[3]))),

			StringComparer.Ordinal
		);

		Assert.IsNotEmpty(mapped, "The import map of docs/ConsumerIntegration.md names no namespace, so this guard checks nothing.");

		List<string> violations = [];

		foreach (string ns in PublicTypeNamespaces().Where(ns => !mapped.Contains(ns)))
		{
			if (!s_unimportedNamespaces.Allows(ns))
			{
				violations.Add(
					s_unimportedNamespaces.Rejection(
						$"{ns} holds a public type, and no row of the import map in docs/ConsumerIntegration.md names it. Add it to the row of its feature, or list it with the reason no host imports it.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_unimportedNamespaces.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Namespaces missing from the import map:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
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
	public void TheBuildHoldsATargetThatFailsADocumentsReference()
	{
		// The target fails the build of a package that references the documents package, so a reference the project files hide
		// from the guard above (a conditional item, a package reference) still stops the build.
		XElement target = BuildTargets.Target("GuardNoDocumentsPackageReferences", "AfterTargets", "ResolveProjectReferences");

		string[] scope =
		[
			"$(MSBuildProjectName.StartsWith('Nickelony.CodeKit.'))",
			"$(MSBuildProjectName.StartsWith('Nickelony.Lsp.'))",
			"$(MSBuildProjectName.StartsWith('Nickelony.Toolkit.'))",
			"!$(MSBuildProjectName.EndsWith('.Tests'))",
			$"'$(MSBuildProjectName)' != '{ViewsPackage}'",
		];

		Assert.IsTrue(
			BuildTargets.ConditionHolds(target, scope),
			$"The condition of the GuardNoDocumentsPackageReferences target lacks one of {string.Join(", ", scope)}, so the target guards the wrong projects."
		);

		foreach (string reference in new[] { "'%(ProjectReference.Filename)'", "'%(PackageReference.Identity)'" })
		{
			Assert.IsTrue(
				target.Elements("Error").Any(error => BuildTargets.ConditionHolds(error, $"{reference} == '{DocumentsPackage}'")),
				$"The GuardNoDocumentsPackageReferences target holds no Error whose condition compares {reference} with {DocumentsPackage}, so that kind of reference passes the build."
			);
		}
	}

	[TestMethod]
	public void TheBuildHoldsATargetThatFailsAHostAgnosticPackageWithAUiFramework()
	{
		XElement target = BuildTargets.Target("GuardHostAgnosticPackages", "BeforeTargets", "CoreCompile");

		Assert.IsTrue(
			BuildTargets.ConditionHolds(target, "$(HostAgnosticPackageNames.Contains(';$(MSBuildProjectName);'))"),
			"The condition of the GuardHostAgnosticPackages target does not test the project name against the HostAgnosticPackageNames list, so the target guards no package."
		);

		string[] checks =
		[
			"'$(UseWPF)' == 'true'",
			"'$(UseWindowsForms)' == 'true'",
			"$(TargetFramework.Contains('-windows'))",
			"$(WpfTypedPackageNames.Contains(';%(ProjectReference.Filename);'))",
			"$(AvaloniaTypedPackageNames.Contains(';%(ProjectReference.Filename);'))",
			"$(UiFrameworkPackageNames.Contains(';%(PackageReference.Identity);'))",
		];

		foreach (string check in checks)
		{
			Assert.IsTrue(
				target.Elements("Error").Any(error => BuildTargets.ConditionHolds(error, check)),
				$"The GuardHostAgnosticPackages target holds no Error whose condition is {check}, so a host-agnostic package can break that part of the rule."
			);
		}
	}

	[TestMethod]
	public void AHostAgnosticLibraryEnablesNoUiFrameworkAndReferencesNoEnginePackage()
	{
		var targets = BuildTargets.Load();

		string[] agnostic = [.. ReadList(targets, "HostAgnosticPackageNames")];
		HashSet<string> enginePackages = [.. ReadList(targets, "WpfTypedPackageNames"), .. ReadList(targets, "AvaloniaTypedPackageNames")];
		HashSet<string> uiFrameworks = [.. ReadList(targets, "UiFrameworkPackageNames")];

		Assert.IsNotEmpty(agnostic, "Directory.Build.targets lists no host-agnostic package, so the guard checks nothing.");
		Assert.IsNotEmpty(enginePackages, "Directory.Build.targets lists no engine-typed package, so the guard checks nothing.");
		Assert.IsNotEmpty(uiFrameworks, "Directory.Build.targets lists no UI-framework package, so the guard checks nothing.");

		List<string> violations = [];

		foreach (string name in agnostic)
		{
			ProjectFile project = RepositoryModel.Project(name);

			foreach (string property in new[] { "UseWPF", "UseWindowsForms" })
			{
				if (project.Document.Descendants(property).Any(element => element.Value.Trim() == "true"))
					violations.Add($"{project.RelativePath}: sets {property} to true.");
			}

			foreach (XElement framework in project.Document.Descendants().Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks"))
			{
				if (framework.Value.Contains("-windows", StringComparison.Ordinal))
					violations.Add($"{project.RelativePath}: targets '{framework.Value.Trim()}', a -windows framework.");
			}

			foreach (string reference in project.ProjectReferences.Where(enginePackages.Contains))
				violations.Add($"{project.RelativePath}: references '{reference}', a package typed to one editor engine.");

			foreach (string package in project.Document.Descendants("PackageReference").Select(item => (string?)item.Attribute("Include")).OfType<string>())
			{
				if (uiFrameworks.Contains(package))
					violations.Add($"{project.RelativePath}: references the UI-framework package '{package}'.");
			}
		}

		Assert.IsEmpty(
			violations,

			"Host-agnostic libraries that take a UI framework:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "A package on the host-agnostic list of Directory.Build.targets runs on any host and operating system, so a UI framework belongs in an engine package."
		);
	}

	[TestMethod]
	public void TheBuildPinsEveryProjectReferenceToItsExactVersion()
	{
		XElement target = BuildTargets.Target("PinProjectReferenceVersions", "AfterTargets", "_GetProjectReferenceVersions");

		XElement? pin = target.Descendants("_ProjectReferencesWithVersions").FirstOrDefault();

		Assert.IsNotNull(pin, "The PinProjectReferenceVersions target changes no _ProjectReferencesWithVersions item, so a pack writes an open version range.");

		Assert.AreEqual(
			"[%(ProjectVersion)]",
			pin.Element("ProjectVersion")?.Value.Trim(),
			"The PinProjectReferenceVersions target does not write the version of a project reference as the exact range [version], so a host can mix package versions."
		);
	}

	[TestMethod]
	public void NoProjectReferencesAProjectOfAnUnrelatedFamily()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			string? engine = EngineSegment(project.Name);

			foreach (string reference in project.ProjectReferences)
			{
				if (engine is not null && EngineSegment(reference) is { } referenced && referenced != engine)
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

	[TestMethod]
	public void TheBuildPackageListsNameEveryLibraryOnTheListOfItsEngine()
	{
		var targets = XDocument.Load(RepositoryPaths.Below("Directory.Build.targets"));
		IReadOnlyList<ProjectFile> libraries = [.. RepositoryModel.SourceProjects];

		List<string> violations = [];

		foreach ((string property, Engine engine) in s_packageLists)
		{
			string[] listed = [.. ReadList(targets, property)];
			string[] expected = [.. libraries.Where(library => EngineOf(library) == engine).Select(library => library.Name)];

			foreach (string name in expected.Except(listed, StringComparer.Ordinal).Order(StringComparer.Ordinal))
			{
				violations.Add(
					$"Directory.Build.targets: {property} does not list the library '{name}'. Add it, because its engine puts it on this list."
				);
			}

			foreach (string name in listed.Except(expected, StringComparer.Ordinal).Order(StringComparer.Ordinal))
			{
				violations.Add(
					$"Directory.Build.targets: {property} lists '{name}', which is not a library of this engine under src. Remove the entry, or move it to the list of its engine."
				);
			}

			foreach (string name in listed.GroupBy(name => name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key))
				violations.Add($"Directory.Build.targets: {property} lists '{name}' more than once.");
		}

		Assert.IsEmpty(
			violations,

			"The package lists of Directory.Build.targets differ from the libraries:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "The host-agnostic guard of the build reads these lists, so a library that is on none of them is not guarded."
		);
	}

	[TestMethod]
	public void ALibraryNamesItsNamespaceAssemblyAndPackageAfterItsProjectFile()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			var document = XDocument.Load(RepositoryPaths.Below(project.RelativePath.Split('/')));

			foreach (string property in new[] { "RootNamespace", "AssemblyName", "PackageId" })
			{
				foreach (XElement element in document.Descendants(property))
				{
					string value = element.Value.Trim();

					if (value.Replace("$(MSBuildProjectName)", project.Name, StringComparison.Ordinal) != project.Name)
					{
						violations.Add(
							$"{project.RelativePath}: sets {property} to '{value}'. The namespace, internals and package-list guards read the project file name '{project.Name}', so the two must agree."
						);
					}
				}
			}
		}

		Assert.IsEmpty(violations, "Project names:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnEditorBindingProjectStatesItsEngineOnceAndTheNameAgrees()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			// An editor binding or its test project is a CodeKit project that names its engine, and so is a sample head.
			string? expected =
				project.Name.StartsWith("Nickelony.CodeKit.", StringComparison.Ordinal) || project.Name.StartsWith("Nickelony.Samples.", StringComparison.Ordinal)
					? EngineSegment(project.Name)
					: null;

			var document = XDocument.Load(RepositoryPaths.Below(project.RelativePath.Split('/')));
			XElement[] engineElements = [.. document.Descendants("EditorEngine")];

			if (
				engineElements.Length != (expected is null ? 0 : 1)
				|| engineElements.Any(element => element.Attribute("Condition") is not null || element.Parent?.Attribute("Condition") is not null)
			)
			{
				violations.Add(
					$"{project.RelativePath}: has {engineElements.Length} EditorEngine element(s), some conditional. An editor binding states EditorEngine exactly once and without a condition, and no other project states it."
				);
			}

			if (
				expected == "Avalonia"
				&& project.IsTestProject
				&& !document.Descendants("IsTestProject").Any(element => element.Value.Trim() == "true")
			)
			{
				violations.Add(
					$"{project.RelativePath}: is an Avalonia test project that does not set IsTestProject itself, so Directory.Build.targets cannot add the Avalonia test packages on a clean restore."
				);
			}

			if (project.EditorEngine != expected)
			{
				violations.Add(
					$"{project.RelativePath}: states EditorEngine '{project.EditorEngine ?? "none"}' where its name puts it on '{expected ?? "none"}'. State <EditorEngine>Wpf</EditorEngine> or <EditorEngine>Avalonia</EditorEngine> once, because Directory.Build.targets derives the define and the Avalonia test packages from it."
				);
			}

			if (document.Descendants("DefineConstants").Any(item => item.Value.Contains("AVALONIAEDIT", StringComparison.Ordinal)))
				violations.Add($"{project.RelativePath}: defines AVALONIAEDIT itself. State <EditorEngine>Avalonia</EditorEngine> instead.");
		}

		Assert.IsEmpty(violations, "Editor engines:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void TheBuildFileDerivesTheEditorEngineGroups()
	{
		const string avalonia = "'$(EditorEngine)' == 'Avalonia'";

		XElement[] groups = [.. BuildTargets.Load().Root!.Elements().Where(group => BuildTargets.ConditionHolds(group, avalonia))];

		Assert.IsTrue(
			groups.Any(group =>
				group.Name.LocalName == "PropertyGroup"
				&& group.Elements("DefineConstants").Any(define => define.Value.Split(';', StringSplitOptions.TrimEntries).Contains("AVALONIAEDIT", StringComparer.Ordinal))
			),
			$"Directory.Build.targets holds no property group with the condition {avalonia} that defines AVALONIAEDIT, which the project model of the guards mirrors."
		);

		foreach (string package in new[] { "Avalonia.Headless", "Avalonia.Skia", "Avalonia.Themes.Fluent" })
		{
			Assert.IsTrue(
				groups.Any(group =>
					group.Name.LocalName == "ItemGroup"
					&& BuildTargets.ConditionHolds(group, "'$(IsTestProject)' == 'true'")
					&& group.Elements("PackageReference").Any(item => (string?)item.Attribute("Include") == package)
				),
				$"Directory.Build.targets gives no Avalonia test project the package {package}, which the project model of the guards mirrors."
			);
		}
	}

	/// <summary>Reports whether a project name lies in a family, which is the segment that follows <c>Nickelony.</c>.</summary>
	private static bool IsOfFamily(string projectName, string family) => projectName.StartsWith($"{Prefix}{family}.", StringComparison.Ordinal);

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
			$"{family} references that cross a family rule:" + Environment.NewLine + string.Join(Environment.NewLine, violations) + Environment.NewLine + reason
		);
	}

	/// <summary>Reports whether a project file declares a package reference to a NuGet package.</summary>
	private static bool References(ProjectFile project, string package) =>
		project.Document.Descendants("PackageReference").Any(reference => (string?)reference.Attribute("Include") == package);

	/// <summary>Every project that a project references, directly or through another reference.</summary>
	private static IReadOnlyCollection<string> ClosureOf(string projectName)
	{
		HashSet<string> closure = new(StringComparer.Ordinal);
		Stack<string> pending = new([projectName]);

		while (pending.Count > 0)
		{
			foreach (string reference in RepositoryModel.Project(pending.Pop()).ProjectReferences)
			{
				if (closure.Add(reference))
					pending.Push(reference);
			}
		}

		return closure;
	}

	/// <summary>Reports whether a project is the package that a prefix names or one of its sub-packages or test projects.</summary>
	private static bool IsFamily(string projectName, string prefix) =>
		projectName == prefix || projectName.StartsWith(prefix + ".", StringComparison.Ordinal);

	/// <summary>
	/// The engine of a library: an editor binding states it with <c>EditorEngine</c>, the key-binding adapters spell it in their names,
	/// and every other library is host-agnostic.
	/// </summary>
	private static Engine EngineOf(ProjectFile project)
	{
		switch (project.EditorEngine)
		{
			case "Avalonia":
				return Engine.Avalonia;

			case "Wpf":
				return Engine.Wpf;
		}

		if (project.Name.EndsWith(".Avalonia", StringComparison.Ordinal))
			return Engine.Avalonia;

		return project.Name.EndsWith(".Wpf", StringComparison.Ordinal) ? Engine.Wpf : Engine.None;
	}

	/// <summary>The package names of one list property, which holds them between semicolons.</summary>
	private static IEnumerable<string> ReadList(XDocument targets, string property)
	{
		XElement? element = targets.Descendants(property).FirstOrDefault();

		Assert.IsNotNull(element, $"Directory.Build.targets defines no {property} property, so the build guard that reads it protects no package.");

		return element.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	/// <summary>The engine a project name states as one of its segments, <c>Wpf</c> or <c>Avalonia</c>, or <see langword="null"/> for an engine-free project.</summary>
	private static string? EngineSegment(string projectName)
	{
		string[] segments = projectName.Split('.');

		return segments.Contains("Wpf", StringComparer.Ordinal) ? "Wpf"
			: segments.Contains("Avalonia", StringComparer.Ordinal) ? "Avalonia"
			: null;
	}

	/// <summary>The families that never reference each other: every pair of language packages, derived from the references.</summary>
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
			foreach (string engine in library.Contains(EnginePlaceholder, StringComparison.Ordinal) ? s_engines : [string.Empty])
			{
				yield return (
					Prefix + library.Replace(EnginePlaceholder, engine, StringComparison.Ordinal),
					[.. mayReference.Select(name => Prefix + name.Replace(EnginePlaceholder, engine, StringComparison.Ordinal))]
				);
			}
		}
	}

	/// <summary>The libraries a project may reference, or <see langword="null"/> when it has no row and is no language package.</summary>
	private static string[]? AllowedReferences(ProjectFile project)
	{
		foreach ((string library, string[] mayReference) in ExpandedRows())
		{
			if (library == project.Name)
				return mayReference;
		}

		return RepositoryModel.LanguagePackages.Any(language => language.Name == project.Name)
			? [.. s_languagePackageMayReference.Select(name => Prefix + name)]
			: null;
	}

	/// <summary>The text of <c>docs/ConsumerIntegration.md</c> from the heading of the import map to the end of the file.</summary>
	private static string ReadImportMap()
	{
		string text = File.ReadAllText(RepositoryPaths.Below("docs", "ConsumerIntegration.md")).ReplaceLineEndings("\n");
		int start = text.IndexOf(ImportMapHeading, StringComparison.Ordinal);

		Assert.IsGreaterThanOrEqualTo(
			0,
			start,
			$"docs/ConsumerIntegration.md holds no '{ImportMapHeading}' section, so the import-map guards check nothing."
		);

		return text[start..];
	}

	/// <summary>The data rows of the table in the import map, without its header row.</summary>
	private static string[] ImportMapRows() =>
		[
			.. ReadImportMap()
				.Split('\n')
				.Skip(1)
				.TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal))
				.Where(line => line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| ---", StringComparison.Ordinal))
				.Skip(1),
		];

	/// <summary>The lines of the first fenced block after a heading.</summary>
	private static string[] ReadFence(string markdown, string heading)
	{
		string[] lines = markdown.ReplaceLineEndings("\n").Split('\n');
		int start = Array.FindIndex(lines, line => line == heading);

		Assert.IsGreaterThanOrEqualTo(0, start, $"The page holds no heading '{heading}'.");

		int open = Array.FindIndex(lines, start, line => line.StartsWith("```", StringComparison.Ordinal));
		int close = Array.FindIndex(lines, open + 1, line => line.StartsWith("```", StringComparison.Ordinal));

		Assert.IsGreaterThan(0, close, $"The section '{heading}' holds no fenced block.");

		return lines[(open + 1)..close];
	}

	/// <summary>The project a diagram name stands for, or <see langword="null"/> for a NuGet package or an engine placeholder.</summary>
	private static string? ResolveDiagramName(string token) => RepositoryModel.HasProject(Prefix + token) ? Prefix + token : null;

	// The namespaces of the public types the baselines of the libraries declare; a nested type's line names its outer type, which is skipped.
	private static IEnumerable<string> PublicTypeNamespaces()
	{
		HashSet<string> types = new(StringComparer.Ordinal);

		foreach (string baseline in RepositoryModel.PublicApiBaselines())
		{
			// A type declaration is the one baseline line without a space: members carry a signature, a value or a modifier.
			foreach (
				string line in File.ReadLines(baseline)
					.Where(line => line.Length > 0 && line[0] != '#' && !line.Contains(' ', StringComparison.Ordinal))
			)
			{
				types.Add(line);
			}
		}

		Assert.IsNotEmpty(types, "The public API baselines declare no type, so the guard that reads them checks nothing.");

		return types
			.Where(type => type.Contains('.', StringComparison.Ordinal))
			.Select(type => type[..type.LastIndexOf('.')])
			.Where(ns => !types.Contains(ns))
			.Distinct(StringComparer.Ordinal)
			.Order(StringComparer.Ordinal);
	}

	private static IEnumerable<string> BacktickTokens(string cell) => BacktickToken().Matches(cell).Select(match => match.Groups["token"].Value);

	private static IEnumerable<string> ExpandEngines(IEnumerable<string> names)
	{
		return names.SelectMany(name =>
			name.Contains(EnginePlaceholder, StringComparison.Ordinal)
				? s_engines.Select(engine => name.Replace(EnginePlaceholder, engine, StringComparison.Ordinal))
				: [name]
		);
	}

	[GeneratedRegex(@"^  (?<name>[A-Za-z][A-Za-z.<>]*)\s{2,}(?<rest>\S.*)$", RegexOptions.CultureInvariant)]
	private static partial Regex DiagramRow();

	[GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.<>]*", RegexOptions.CultureInvariant)]
	private static partial Regex DiagramToken();

	[GeneratedRegex("`(?<token>[^`]+)`", RegexOptions.CultureInvariant)]
	private static partial Regex BacktickToken();
}
