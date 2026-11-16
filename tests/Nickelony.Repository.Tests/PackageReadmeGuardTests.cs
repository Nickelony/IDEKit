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

	/// <summary>Finds the lines of a readme that open a callout, such as a warning or a note.</summary>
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

	[GeneratedRegex(@"^\s*>\s*\[!(?:NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex Callout();

	[GeneratedRegex(@"^\*\*[^*\s][^*]*\*\*")]
	private static partial Regex BoldSummary();

	[GeneratedRegex(
		@"^\[!\[\.NET\]\(https://img\.shields\.io/badge/\.NET-(?<version>\d+\.\d+)-512BD4\.svg\)\]\(https://dotnet\.microsoft\.com/download/dotnet/\k<version>\)$"
	)]
	private static partial Regex DotNetBadge();
}
