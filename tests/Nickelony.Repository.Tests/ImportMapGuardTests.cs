using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The import map of <c>docs/ConsumerIntegrationImportMap.md</c> names real packages and namespaces, lists the packages
/// that NuGet brings with each host package, and covers every namespace that holds a public type.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class ImportMapGuardTests
{
	private const string Guard = nameof(ImportMapGuardTests);
	private const string ImportMapHeading = "## Packages and imports by feature";

	// A namespace that holds a public type and that no row of the import map names, because no host imports it.
	private static readonly AllowList s_unimportedNamespaces = new("unimported namespaces");

	[TestMethod]
	public void TheImportMapNamesRealPackagesAndNamespaces()
	{
		List<string> violations = [];

		string[] rows = ImportMapRows();

		Assert.IsNotEmpty(rows, "docs/ConsumerIntegrationImportMap.md holds no import map, so this guard checks nothing.");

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
			"docs/ConsumerIntegrationImportMap.md differs from the repository:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	[TestMethod]
	public void TheHostRowsOfTheImportMapNameExactlyWhatNuGetBringsWithTheirPackages()
	{
		const string markerText = "NuGet brings";

		List<string> violations = [];
		int hostRows = 0;

		foreach (string row in ImportMapRows())
		{
			string packages = row.Split('|', StringSplitOptions.TrimEntries)[2];
			int marker = packages.IndexOf(markerText, StringComparison.Ordinal);

			if (marker < 0)
				continue;

			hostRows++;

			foreach (
				string engine in packages.Contains(ProjectGraph.EnginePlaceholder, StringComparison.Ordinal) ? ProjectGraph.Engines : [string.Empty]
			)
			{
				string[] referenced =
				[
					.. BacktickTokens(packages[..marker])
						.Select(name => name.Replace(ProjectGraph.EnginePlaceholder, engine, StringComparison.Ordinal)),
				];

				HashSet<string> listed =
				[
					.. BacktickTokens(packages[marker..])
						.Select(name => name.Replace(ProjectGraph.EnginePlaceholder, engine, StringComparison.Ordinal)),
				];

				HashSet<string> brought = [.. referenced.SelectMany(ProjectGraph.ClosureOf)];
				brought.ExceptWith(referenced);

				if (!listed.SetEquals(brought))
				{
					violations.Add(
						$"'{string.Join(", ", referenced)}': the row lists [{string.Join(", ", listed.Order(StringComparer.Ordinal))}] after '{markerText}', and the references bring [{string.Join(", ", brought.Order(StringComparer.Ordinal))}]."
					);
				}
			}
		}

		Assert.IsGreaterThan(0, hostRows, $"No row of the import map says '{markerText}', so no common host names what its packages bring.");

		Assert.IsEmpty(
			violations,

			"Host rows of docs/ConsumerIntegrationImportMap.md differ from the project references:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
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

		Assert.IsNotEmpty(mapped, "The import map of docs/ConsumerIntegrationImportMap.md names no namespace, so this guard checks nothing.");

		List<string> violations = [];

		foreach (string ns in PublicTypeNamespaces().Where(ns => !mapped.Contains(ns)))
		{
			if (!s_unimportedNamespaces.Allows(ns))
			{
				violations.Add(
					s_unimportedNamespaces.Rejection(
						$"{ns} holds a public type, and no row of the import map in docs/ConsumerIntegrationImportMap.md names it. Add it to the row of its feature, or list it with the reason no host imports it.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_unimportedNamespaces.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Namespaces missing from the import map:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>
	/// The text of <c>docs/ConsumerIntegrationImportMap.md</c> from the heading of the import map to the end of the file.
	/// </summary>
	private static string ReadImportMap()
	{
		string text = File.ReadAllText(RepositoryPaths.Below("docs", "ConsumerIntegrationImportMap.md")).ReplaceLineEndings("\n");
		int start = text.IndexOf(ImportMapHeading, StringComparison.Ordinal);

		Assert.IsGreaterThanOrEqualTo(
			0,
			start,
			$"docs/ConsumerIntegrationImportMap.md holds no '{ImportMapHeading}' section, so the import-map guards check nothing."
		);

		return text[start..];
	}

	/// <summary>The data rows of the table in the import map, without its header row.</summary>
	private static string[] ImportMapRows()
	{
		return
		[
			.. ReadImportMap()
				.Split('\n')
				.Skip(1)
				.TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal))
				.Where(line => line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| ---", StringComparison.Ordinal))
				.Skip(1),
		];
	}

	// The namespaces of the public types the baselines of the libraries declare; a nested type's line names its outer type, which is skipped.
	private static IEnumerable<string> PublicTypeNamespaces()
	{
		HashSet<string> types = [.. RepositoryModel.PublicTypeNames()];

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
			name.Contains(ProjectGraph.EnginePlaceholder, StringComparison.Ordinal)
				? ProjectGraph.Engines.Select(engine => name.Replace(ProjectGraph.EnginePlaceholder, engine, StringComparison.Ordinal))
				: [name]
		);
	}

	[GeneratedRegex("`(?<token>[^`]+)`", RegexOptions.CultureInvariant)]
	private static partial Regex BacktickToken();
}
