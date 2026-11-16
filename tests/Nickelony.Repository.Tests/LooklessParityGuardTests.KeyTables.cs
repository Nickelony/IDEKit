using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The ThemingEditorKeysGuide lists each key of the editor look and the drawn surfaces in a table of rows
/// with a surface, a key and what it sets, so a host finds the key to override without reading the holder. The guard
/// keeps the table and the holders in step.
/// </summary>
/// <remarks>
/// A holder is <c>EditorResourceKeys</c>, <c>LanguageFeaturesResourceKeys</c> or <c>EditorAvalonDockResourceKeys</c>.
/// A surface is the first column of a row, and every key of a holder whose name starts with a listed surface
/// needs a row, so a key added to a listed surface fails the guard until the table names it.
/// </remarks>
public sealed partial class LooklessParityGuardTests
{
	private static readonly Regex s_keyTableRow = KeyTableRow();

	private static readonly Regex s_declaredKey = DeclaredKey();

	[TestMethod]
	public void TheThemingEditorKeysGuideHasARowForEveryKeyOfAListedSurface_AndNoRowForAKeyThatNoHolderDeclares()
	{
		string[] holders =
		[
			RepositoryPaths.Below("shared", "Editor", "EditorResourceKeys.cs"),
			RepositoryPaths.Below("shared", "Editor.LanguageFeatures", "LanguageFeaturesResourceKeys.cs"),

			RepositoryPaths.Below(
				"src",
				"CodeKit",
				"Documents",
				"Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf",
				"EditorAvalonDockResourceKeys.cs"
			),
		];

		HashSet<string> declared =
		[
			.. holders.SelectMany(holder => s_declaredKey.Matches(File.ReadAllText(holder))).Select(match => match.Groups["key"].Value),
		];

		List<(string Surface, string Key)> rows =
		[
			.. s_keyTableRow
				.Matches(File.ReadAllText(RepositoryPaths.Below("docs", "ThemingEditorKeysGuide.md")))
				.Select(match => (match.Groups["surface"].Value, match.Groups["key"].Value)),
		];

		Assert.IsNotEmpty(rows, "The ThemingEditorKeysGuide has no key table, so the guard checks nothing.");

		HashSet<string> surfaces = [.. rows.Select(row => row.Surface)];
		HashSet<string> listed = [.. rows.Select(row => row.Key)];

		List<string> violations = [];

		foreach ((string surface, string key) in rows)
		{
			if (!declared.Contains(key))
				violations.Add($"The row of {key} names a key that no holder declares.");
			else if (!key.StartsWith(OwnerPrefix(surface), StringComparison.Ordinal))
				violations.Add($"The row of {key} names the surface {surface}, which the key does not start with.");
		}

		foreach (
			string key in declared
				.Where(key => !listed.Contains(key) && surfaces.Any(surface => key.StartsWith(OwnerPrefix(surface), StringComparison.Ordinal)))
				.Order(StringComparer.Ordinal)
		)
		{
			violations.Add($"The key {key} belongs to a surface of the table and has no row.");
		}

		Assert.IsEmpty(
			violations,
			"The key table of the ThemingEditorKeysGuide leaves the holders:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	[GeneratedRegex(@"^\| `(?<surface>\w+)` \| `(?<key>\w+)` \| .+ \|\s*$", RegexOptions.Multiline | RegexOptions.Compiled)]
	private static partial Regex KeyTableRow();

	[GeneratedRegex(@"public static ResourceKey (?<key>\w+) \{ get; \}", RegexOptions.Compiled)]
	private static partial Regex DeclaredKey();
}
