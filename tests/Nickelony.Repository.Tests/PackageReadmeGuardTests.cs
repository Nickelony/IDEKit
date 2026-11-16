using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Every package readme opens with the same header, so the NuGet page of each package reads alike: the title,
/// a bold summary, the three badges and the paragraph that says what the package does. A readme holds no callout,
/// because NuGet does not render one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class PackageReadmeGuardTests
{
	private const string LicenseBadge =
		"[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)";

	[TestMethod]
	public void EveryPackageReadmeOpensWithTheSameSummaryAndBadgeBlock()
	{
		ProjectFile[] packages = [.. RepositoryModel.SourceProjects];

		Assert.IsNotEmpty(packages, "The repository model lists no package, so the guard checks nothing.");

		List<string> violations = [];

		foreach (ProjectFile package in packages)
		{
			string path = Path.Combine(RepositoryPaths.Root(), package.RelativeDirectory, "README.md");

			if (!File.Exists(path))
			{
				violations.Add($"{package.Name} has no README.md.");
				continue;
			}

			violations.AddRange(HeaderViolations(package.Name, File.ReadAllLines(path)));
		}

		Assert.IsEmpty(
			violations,

			"A package readme must open with its title, a bold summary, the NuGet, license and .NET badges and a paragraph:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void NoPackageReadmeHoldsACallout()
	{
		List<string> violations = [];

		foreach (ProjectFile package in RepositoryModel.SourceProjects)
		{
			string path = Path.Combine(RepositoryPaths.Root(), package.RelativeDirectory, "README.md");

			if (File.Exists(path))
				violations.AddRange(CalloutViolations(package.Name, File.ReadAllLines(path)));
		}

		Assert.IsEmpty(
			violations,

			"A package readme is shown on NuGet, which does not render the callout syntax, so it shows the marker as text. Write the warning as a sentence:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void EveryTableRowOfAReadmeHasTheCellCountOfItsHeader()
	{
		string root = RepositoryPaths.Root();

		List<(string Name, string Path)> readmes =
		[
			("README.md", Path.Combine(root, "README.md")),
			.. RepositoryModel.SourceProjects.Select(package => (package.Name, Path.Combine(root, package.RelativeDirectory, "README.md"))),
		];

		List<string> violations = [];
		int tables = 0;

		foreach ((string name, string path) in readmes.Where(readme => File.Exists(readme.Path)))
		{
			string[] lines = File.ReadAllLines(path);

			tables += TableCount(lines);
			violations.AddRange(TableViolations(name, lines));
		}

		Assert.IsGreaterThan(0, tables, "No readme holds a table, so the guard checks nothing.");

		Assert.IsEmpty(
			violations,

			"A row with another cell count than its header renders with a missing cell or an extra one, and the readme of a package is shown on NuGet:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
		);
	}

	/// <summary>Finds the rows of a Markdown table that hold another number of cells than the header row.</summary>
	/// <param name="name">The readme the lines belong to.</param>
	/// <param name="lines">The lines of the readme.</param>
	internal static List<string> TableViolations(string name, string[] lines)
	{
		List<string> violations = [];
		int headerCells = 0;

		foreach (TableLine line in TableLines(lines))
		{
			if (line.IsHeader)
				headerCells = line.Cells;
			else if (line.Cells != headerCells)
				violations.Add($"{name}: line {line.Number} has {line.Cells} cells and its header has {headerCells}.");
		}

		return violations;
	}

	/// <summary>Counts the tables of a readme, each a header row followed by a delimiter row.</summary>
	/// <param name="lines">The lines of the readme.</param>
	internal static int TableCount(string[] lines) => TableLines(lines).Count(line => line.IsHeader);

	/// <summary>Finds the callout lines of a readme, such as a warning or a note.</summary>
	/// <param name="packageName">The package the readme belongs to.</param>
	/// <param name="lines">The lines of the readme.</param>
	internal static List<string> CalloutViolations(string packageName, string[] lines)
	{
		List<string> violations = [];

		for (int index = 0; index < lines.Length; index++)
		{
			if (Callout().IsMatch(lines[index]))
				violations.Add($"{packageName}: line {index + 1} opens a callout.");
		}

		return violations;
	}

	private static List<string> HeaderViolations(string packageName, string[] lines)
	{
		List<string> violations = [];

		if (lines.Length == 0 || lines[0] != $"# {packageName}")
			violations.Add($"{packageName}: the first line is not '# {packageName}'.");

		if (lines.Length < 3 || lines[1].Length != 0)
		{
			violations.Add($"{packageName}: a blank line must follow the title.");
			return violations;
		}

		int summaryEnd = Array.FindIndex(lines, 2, line => line.Length == 0);

		if (summaryEnd < 0)
		{
			violations.Add($"{packageName}: the readme holds no blank line after the summary.");
			return violations;
		}

		if (!BoldSummary().IsMatch(string.Join(' ', lines[2..summaryEnd])))
			violations.Add($"{packageName}: the line after the title must open with a bold summary ('**...**').");

		string[] expectedBadges =
		[
			$"[![NuGet](https://img.shields.io/nuget/v/{packageName}.svg)](https://www.nuget.org/packages/{packageName})",
			LicenseBadge,
		];

		string[] actualBadges = [.. lines.Skip(summaryEnd + 1).Take(3)];

		if (
			actualBadges.Length < 3
			|| actualBadges[0] != expectedBadges[0]
			|| actualBadges[1] != expectedBadges[1]
			|| !DotNetBadge().IsMatch(actualBadges[2])
		)
		{
			violations.Add(
				$"{packageName}: the three lines after the summary must be the NuGet, license and .NET badges, the first being '{expectedBadges[0]}'."
			);

			return violations;
		}

		int paragraph = summaryEnd + 5;

		bool hasParagraph =
			lines.Length > paragraph && lines[paragraph - 1].Length == 0 && lines[paragraph].Length != 0 && !lines[paragraph].StartsWith('#');

		if (!hasParagraph)
			violations.Add($"{packageName}: a paragraph that says what the package does must follow the badges.");

		return violations;
	}

	// A table is a row that opens with a pipe and is followed by a delimiter row; its rows go on until a line that opens with no pipe.
	// A pipe splits a cell as GitHub reads it unless a backslash escapes it, and that holds inside a code span as well.
	private static IEnumerable<TableLine> TableLines(string[] lines)
	{
		bool fenced = false;
		bool inTable = false;

		for (int index = 0; index < lines.Length; index++)
		{
			string line = lines[index].Trim();

			if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
			{
				fenced = !fenced;

				inTable = false;
				continue;
			}

			if (fenced || !line.StartsWith('|'))
			{
				inTable = false;
				continue;
			}

			int cells = CellCount(line);

			if (inTable)
			{
				yield return new TableLine(index + 1, cells, IsHeader: false);
			}
			else if (index + 1 < lines.Length && DelimiterRow().IsMatch(lines[index + 1].Trim()))
			{
				inTable = true;
				yield return new TableLine(index + 1, cells, IsHeader: true);
			}
		}
	}

	private static int CellCount(string row)
	{
		string inner = row[1..];

		if (inner.EndsWith('|') && !inner.EndsWith(@"\|", StringComparison.Ordinal))
			inner = inner[..^1];

		return UnescapedPipe().Split(inner).Length;
	}

	private readonly record struct TableLine(int Number, int Cells, bool IsHeader);

	[GeneratedRegex(@"^\s*>\s*\[!(?:NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex Callout();

	[GeneratedRegex(@"^\|(?:\s*:?-+:?\s*\|)+$")]
	private static partial Regex DelimiterRow();

	[GeneratedRegex(@"(?<!\\)\|")]
	private static partial Regex UnescapedPipe();

	[GeneratedRegex(@"^\*\*[^*\s][^*]*\*\*")]
	private static partial Regex BoldSummary();

	[GeneratedRegex(
		@"^\[!\[\.NET\]\(https://img\.shields\.io/badge/\.NET-(?<version>\d+\.\d+)-512BD4\.svg\)\]\(https://dotnet\.microsoft\.com/download/dotnet/\k<version>\)$"
	)]
	private static partial Regex DotNetBadge();
}
