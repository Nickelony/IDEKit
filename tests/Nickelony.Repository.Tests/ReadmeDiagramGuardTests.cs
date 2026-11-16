using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The dependency diagram of the root <c>README.md</c> lists the references of every library, so a reader sees
/// the layering without opening a project file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class ReadmeDiagramGuardTests
{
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

			foreach (string engine in row.Groups["name"].Value.Contains("<Engine>", StringComparison.Ordinal) ? ProjectGraph.Engines : [string.Empty])
			{
				string name = row.Groups["name"].Value.Replace("<Engine>", engine, StringComparison.Ordinal);
				diagram[name] = [.. tokens.Select(token => token.Replace("<Engine>", engine, StringComparison.Ordinal))];
			}
		}

		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			string name = project.Name[ProjectGraph.Prefix.Length..];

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

	/// <summary>
	/// The project a diagram name stands for, or <see langword="null"/> for a NuGet package or an engine placeholder.
	/// </summary>
	private static string? ResolveDiagramName(string token) =>
		RepositoryModel.HasProject(ProjectGraph.Prefix + token) ? ProjectGraph.Prefix + token : null;

	[GeneratedRegex(@"^  (?<name>[A-Za-z][A-Za-z.<>]*)\s{2,}(?<rest>\S.*)$", RegexOptions.CultureInvariant)]
	private static partial Regex DiagramRow();

	[GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.<>]*", RegexOptions.CultureInvariant)]
	private static partial Regex DiagramToken();
}
