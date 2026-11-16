using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The Linux job of <c>build.yml</c> builds and runs every test project that has no editor-engine
/// or Windows dependency, so a suite that needs no desktop is never left to the Windows job alone.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class CiWorkflowGuardTests
{
	// The engine-free test projects that the Linux job builds without running, each with the reason.
	private static readonly Dictionary<string, string> s_builtOnly = new(StringComparer.Ordinal)
	{
		["Nickelony.Lsp.Roslyn.Tests"] = "it compiles on Linux, and its suites run on the Windows job",
	};

	// The engine-free test projects that the Linux job neither builds nor runs, each with the reason.
	private static readonly Dictionary<string, string> s_windowsOnly = new(StringComparer.Ordinal)
	{
		["Nickelony.Repository.Tests"] = "its guards read the whole checkout and run once, on the Windows job",
	};

	[GeneratedRegex(@"^\s+dotnet build (?<path>tests/\S+)\s*$", RegexOptions.Multiline)]
	private static partial Regex BuildLine();

	[GeneratedRegex(@"dotnet test (?<path>tests/\S+) --no-build", RegexOptions.Multiline)]
	private static partial Regex TestLine();

	[TestMethod]
	public void TheLinuxJobBuildsAndRunsEveryEngineFreeTestProject()
	{
		string job = LinuxJob();

		IReadOnlySet<string> built = Paths(BuildLine(), job);
		IReadOnlySet<string> run = Paths(TestLine(), job);

		List<string> violations = [];

		foreach (ProjectFile project in EngineFreeTestProjects())
		{
			if (s_windowsOnly.ContainsKey(project.Name))
				continue;

			if (!built.Contains(project.RelativeFolder))
				violations.Add($"{project.Name} is not built by the Linux job. Add `dotnet build {project.RelativeFolder}` to its Build step.");

			if (!run.Contains(project.RelativeFolder) && !s_builtOnly.ContainsKey(project.Name))
			{
				violations.Add(
					$"{project.Name} is not run by the Linux job. Add a Test step with `dotnet test {project.RelativeFolder} --no-build`, or list the project in s_builtOnly with the reason."
				);
			}
		}

		Assert.IsEmpty(violations, "Linux job:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void TheLinuxJobNamesOnlyProjectsThatExist()
	{
		string job = LinuxJob();
		HashSet<string> known = [.. RepositoryModel.Projects.Select(project => project.RelativeFolder)];

		string[] unknown =
		[
			.. Paths(BuildLine(), job).Concat(Paths(TestLine(), job)).Where(path => !known.Contains(path)).Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(unknown, $"The Linux job names a folder that holds no project: {string.Join(", ", unknown)}.");
	}

	[TestMethod]
	public void TheExemptionsNameProjectsThatAreStillEngineFreeTestProjects()
	{
		HashSet<string> names = [.. EngineFreeTestProjects().Select(project => project.Name)];

		string[] stale = [.. s_builtOnly.Keys.Concat(s_windowsOnly.Keys).Where(name => !names.Contains(name)).Order(StringComparer.Ordinal)];

		Assert.IsEmpty(
			stale,
			$"An exemption of {nameof(CiWorkflowGuardTests)} names no engine-free test project, so delete it: {string.Join(", ", stale)}."
		);
	}

	// The test projects whose build needs no engine package and no Windows target, which the Linux job can build and run.
	private static IEnumerable<ProjectFile> EngineFreeTestProjects()
	{
		return RepositoryModel
			.Projects.Where(project => project.IsTestProject)
			.Where(project => project.EditorEngine is null && project.AdapterEngine is null)
			.Where(project => HasProperty(project.Document, "IsTestProject", "true"))
			.Where(project =>
				!project.Document.Descendants("TargetFramework").Any(framework => framework.Value.Contains("-windows", StringComparison.Ordinal))
			)
			.Where(project => !project.Document.Descendants("UseWPF").Any() && !project.Document.Descendants("UseWindowsForms").Any());
	}

	private static bool HasProperty(XDocument document, string name, string value) =>
		document.Descendants(name).Any(element => string.Equals(element.Value.Trim(), value, StringComparison.OrdinalIgnoreCase));

	// The text of the job named linux, which ends where the next job of the workflow starts.
	private static string LinuxJob()
	{
		string workflow = File.ReadAllText(RepositoryPaths.Below(".github", "workflows", "build.yml"));
		Match start = LinuxJobHeader().Match(workflow);

		Assert.IsTrue(
			start.Success,
			"build.yml holds no job named linux, so this guard reads nothing. If the job was renamed, update " + nameof(CiWorkflowGuardTests) + "."
		);

		Match next = JobHeader().Match(workflow[(start.Index + start.Length)..]);

		return next.Success ? workflow.Substring(start.Index, start.Length + next.Index) : workflow[start.Index..];
	}

	private static HashSet<string> Paths(Regex pattern, string text) => [.. pattern.Matches(text).Select(match => match.Groups["path"].Value)];

	[GeneratedRegex(@"^  linux:\s*$", RegexOptions.Multiline)]
	private static partial Regex LinuxJobHeader();

	[GeneratedRegex(@"^  [a-z][a-z0-9-]*:\s*$", RegexOptions.Multiline)]
	private static partial Regex JobHeader();
}
