using System;
using System.Collections.Generic;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A project sits in the folder its id names: <c>src/{Family}/</c> for a package, <c>tests/{Family}/</c> for its test project,
/// directly below <c>samples/</c> for a sample host, and directly below <c>benchmarks/</c> for a benchmark project. Inside <c>CodeKit</c> a project of an editor engine sits in that engine's folder,
/// and inside <c>Toolkit</c> a package of a group sits in the group's folder, so a reader finds a project from its id alone.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class ProjectLayoutGuardTests
{
	// The one project that tests the repository rather than a family, which sits directly below tests.
	private const string RepositoryTestsProject = "Nickelony.Repository.Tests";

	private static readonly string[] s_families = ["CodeKit", "Lsp", "Toolkit"];

	[TestMethod]
	public void EveryProjectSitsInTheFolderItsIdNames()
	{
		IReadOnlyList<(string Name, string Directory)> projects =
		[
			.. RepositoryModel.Projects.Select(project => (project.Name, Directory: project.RelativeDirectory)),
		];

		IReadOnlySet<string> groups = GroupFolders(projects);

		foreach (string family in s_families)
		{
			Assert.IsTrue(
				projects.Any(project => project.Directory.StartsWith($"src/{family}/", StringComparison.Ordinal)),
				$"No project sits below src/{family}, so the layout guard reads nothing of the family. If the folder was renamed, update the family list of {nameof(ProjectLayoutGuardTests)}."
			);

			Assert.IsTrue(
				projects.Any(project => project.Directory.StartsWith($"tests/{family}/", StringComparison.Ordinal)),
				$"No project sits below tests/{family}, so the layout guard reads nothing of the family. If the folder was renamed, update the family list of {nameof(ProjectLayoutGuardTests)}."
			);
		}

		Assert.IsTrue(
			groups.Contains("Wpf") && groups.Contains("Avalonia") && groups.Count >= 5,
			$"The group folders under src/CodeKit and src/Toolkit were not found (read: {string.Join(", ", groups.Order(StringComparer.Ordinal))}), so the guard checks no group."
		);

		IReadOnlyList<string> violations = LayoutViolations(projects, groups);

		Assert.IsEmpty(violations, "Project folders:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ACleanLayoutIsAccepted()
	{
		HashSet<string> groups = new(["Wpf", "Avalonia", "QuickPick", "AsyncCoordination"], StringComparer.Ordinal);

		(string, string)[] projects =
		[
			("Nickelony.CodeKit.Editor", "src/CodeKit/Nickelony.CodeKit.Editor"),
			("Nickelony.CodeKit.Editor.Wpf.Tests", "tests/CodeKit/Wpf/Nickelony.CodeKit.Editor.Wpf.Tests"),
			("Nickelony.Toolkit.QuickPick.Wpf", "src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Wpf"),
			("Nickelony.Toolkit.AsyncCoordination.Wpf", "src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination.Wpf"),

			(
				"Nickelony.Toolkit.AsyncCoordination.Avalonia.Tests",
				"tests/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination.Avalonia.Tests"
			),

			("Nickelony.Toolkit.LocalPaths", "src/Toolkit/Nickelony.Toolkit.LocalPaths"),
			("Nickelony.Lsp.Client.Tests.FakeServer", "tests/Lsp/Nickelony.Lsp.Client.Tests.FakeServer"),
			("Nickelony.Samples.Wpf.Tests", "tests/Samples/Nickelony.Samples.Wpf.Tests"),
			("Nickelony.Samples.Wpf", "samples/Nickelony.Samples.Wpf"),
			("Nickelony.Benchmarks", "benchmarks/Nickelony.Benchmarks"),
			(RepositoryTestsProject, "tests/" + RepositoryTestsProject),
		];

		Assert.IsEmpty(LayoutViolations(projects, groups), "A project that sits where its id says was reported.");
	}

	[TestMethod]
	[DataRow("Nickelony.Toolkit.LocalPaths", "src/CodeKit/Nickelony.Toolkit.LocalPaths", DisplayName = "a package below another family")]
	[DataRow("Nickelony.CodeKit.Editor.Wpf", "src/CodeKit/Nickelony.CodeKit.Editor.Wpf", DisplayName = "an engine project outside its engine folder")]
	[DataRow(
		"Nickelony.CodeKit.Editor.Wpf",
		"src/CodeKit/Avalonia/Nickelony.CodeKit.Editor.Wpf",
		DisplayName = "an engine project in another engine's folder"
	)]
	[DataRow("Nickelony.CodeKit.Editor", "src/CodeKit/Wpf/Nickelony.CodeKit.Editor", DisplayName = "a neutral project in an engine folder")]
	[DataRow(
		"Nickelony.Toolkit.QuickPick.Files",
		"src/Toolkit/Nickelony.Toolkit.QuickPick.Files",
		DisplayName = "a group package outside its group folder"
	)]
	[DataRow(
		"Nickelony.Toolkit.AsyncCoordination.Wpf",
		"src/Toolkit/Nickelony.Toolkit.AsyncCoordination.Wpf",
		DisplayName = "a dispatcher adapter outside its group folder"
	)]
	[DataRow(
		"Nickelony.Toolkit.FuzzyMatching",
		"src/Toolkit/QuickPick/Nickelony.Toolkit.FuzzyMatching",
		DisplayName = "a package inside a group it is not named for"
	)]
	[DataRow("Nickelony.Toolkit.QuickPick", "src/Toolkit/QuickPick/Wpf/Nickelony.Toolkit.QuickPick", DisplayName = "a project one folder too deep")]
	[DataRow("Nickelony.Samples.Wpf", "samples/Hosts/Nickelony.Samples.Wpf", DisplayName = "a sample below a folder")]
	[DataRow("Nickelony.Benchmarks", "benchmarks/Hosts/Nickelony.Benchmarks", DisplayName = "a benchmark project below a folder")]
	[DataRow("Nickelony.Lsp.Client", "src/Lsp/Client", DisplayName = "a folder that differs from the project name")]
	public void APlantedViolationIsReported(string name, string directory)
	{
		HashSet<string> groups = new(["Wpf", "Avalonia", "QuickPick", "AsyncCoordination"], StringComparer.Ordinal);

		IReadOnlyList<string> violations = LayoutViolations([(name, directory)], groups);

		Assert.HasCount(1, violations, $"'{directory}' holds '{name}' against its id, and the guard did not report it exactly once.");
	}

	/// <summary>The checks of one project list: each entry gets the folder its id derives, or a message naming what differs.</summary>
	private static IReadOnlyList<string> LayoutViolations(IEnumerable<(string Name, string Directory)> projects, IReadOnlySet<string> groups)
	{
		List<string> violations = [];

		foreach ((string name, string directory) in projects)
		{
			string[] folders = directory.Split('/');
			string[] id = name.Split('.');

			string[] expected;

			if (folders[0] is "samples" or "benchmarks")
			{
				expected = [folders[0], name];
			}
			else if (name == RepositoryTestsProject)
			{
				expected = ["tests", name];
			}
			else if (id.Length < 3 || id[0] != "Nickelony")
			{
				violations.Add($"{directory}: the project id '{name}' does not read Nickelony.{{Family}}.{{Package}}, so no folder follows from it.");
				continue;
			}
			else
			{
				string[] group = GroupOf(id, groups) is { } folder ? [folder] : [];
				expected = [folders[0], id[1], .. group, name];
			}

			if (!folders.SequenceEqual(expected, StringComparer.Ordinal))
				violations.Add($"{directory}: the id '{name}' places the project at '{string.Join('/', expected)}'.");
		}

		return violations;
	}

	// A group folder holds the packages whose id names it; an engine folder holds the CodeKit projects of that engine.
	private static string? GroupOf(string[] id, IReadOnlySet<string> groups)
	{
		string? candidate = id[1] switch
		{
			"CodeKit" => id.Last(segment => segment != "Tests") is "Wpf" or "Avalonia" ? id.Last(segment => segment != "Tests") : null,
			"Toolkit" => id[2],
			_ => null,
		};

		return candidate is not null && groups.Contains(candidate) ? candidate : null;
	}

	// The folders that sit between a family folder and its projects under src: the engine folders of CodeKit and the groups of Toolkit.
	private static IReadOnlySet<string> GroupFolders(IEnumerable<(string Name, string Directory)> projects)
	{
		return projects
			.Select(project => project.Directory.Split('/'))
			.Where(folders => folders is ["src", _, _, _])
			.Select(folders => folders[2])
			.ToHashSet(StringComparer.Ordinal);
	}
}
