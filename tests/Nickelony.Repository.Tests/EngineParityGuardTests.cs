using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The two halves of an engine seam declare the same internal member names, so shared code that calls one half compiles
/// against the other. The comparison reads member names, not signatures, which differ by the toolkit types.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class EngineParityGuardTests
{
	private const string Guard = nameof(EngineParityGuardTests);

	// The seams of each family: the folder of the WPF half and of the Avalonia half, and the symbol that selects the Avalonia branch. A CodeKit
	// feature holds both halves side by side, so each WPF project of CodeKit pairs with the Avalonia project of the same name, where either half
	// holds a seam.
	private static readonly (string WpfRoot, string AvaloniaRoot, string AvaloniaSymbol)[] s_families =
	[
		.. CodeKitFamilies(),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Wpf/",
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Avalonia/",
			"AVALONIAQUICKPICK"
		),

		(
			"src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Wpf/",
			"src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Avalonia/",
			"AVALONIATREELIST"
		),

		(
			"src/Toolkit/DragDrop/Nickelony.Toolkit.DragDrop.Wpf/",
			"src/Toolkit/DragDrop/Nickelony.Toolkit.DragDrop.Avalonia/",
			"AVALONIADRAGDROP"
		),
	];

	// A member only one half declares, keyed "{pair}: {half} only: {member}", where the pair is the type name and the half is Wpf or Avalonia.
	private static readonly AllowList s_differences = new("engine parity differences");

	[TestMethod]
	public void EachSeamDeclaresTheMemberNamesOfItsTwin()
	{
		List<string> violations = [];
		Dictionary<string, (int Pairs, List<string> Roots)> compared = new(StringComparer.Ordinal);

		foreach ((string wpfRoot, string avaloniaRoot, string avaloniaSymbol) in s_families)
		{
			string[] wpfSeams = [.. SeamsUnder(wpfRoot)];
			string[] avaloniaSeams = [.. SeamsUnder(avaloniaRoot)];

			Dictionary<string, string> wpfByKey = wpfSeams.ToDictionary(path => SeamKey(path, wpfRoot, "Wpf"), StringComparer.Ordinal);

			Dictionary<string, string> avaloniaByKey = avaloniaSeams.ToDictionary(
				path => SeamKey(path, avaloniaRoot, "Avalonia"),
				StringComparer.Ordinal
			);

			int pairs = wpfByKey.Keys.Intersect(avaloniaByKey.Keys, StringComparer.Ordinal).Count();

			(int Pairs, List<string> Roots) family = compared.GetValueOrDefault(avaloniaSymbol, (0, []));
			family.Roots.Add($"{wpfRoot} ({wpfSeams.Length} seams) and {avaloniaRoot} ({avaloniaSeams.Length} seams)");
			compared[avaloniaSymbol] = (family.Pairs + pairs, family.Roots);

			foreach (string key in wpfByKey.Keys.Union(avaloniaByKey.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
			{
				if (!wpfByKey.TryGetValue(key, out string? wpf) || !avaloniaByKey.TryGetValue(key, out string? avalonia))
				{
					string half = wpfByKey.ContainsKey(key) ? "Wpf" : "Avalonia";

					violations.Add(
						$"The seam {key} exists in the {half} binding only, so shared code that calls it does not compile against the other."
					);

					continue;
				}

				string type = System.IO.Path.GetFileNameWithoutExtension(wpf);
				Compare(type, wpf: MemberNames(wpf, type, symbols: []), avalonia: MemberNames(avalonia, type, symbols: [avaloniaSymbol]), violations);
			}
		}

		foreach ((string symbol, (int pairs, List<string> roots)) in compared)
		{
			if (pairs == 0)
			{
				violations.Add(
					$"The {symbol} family holds {string.Join("; ", roots)}, and no seam has a twin, so the guard compares nothing. "
						+ $"If a folder was renamed, update the roots in {nameof(s_families)}."
				);
			}
		}

		violations.AddRange(s_differences.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Seam halves differ:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	private static IEnumerable<(string WpfRoot, string AvaloniaRoot, string AvaloniaSymbol)> CodeKitFamilies()
	{
		return RepositoryModel
			.Projects.Where(project =>
				project.RelativeDirectory.StartsWith("src/CodeKit/", StringComparison.Ordinal)
				&& project.Name.EndsWith(".Wpf", StringComparison.Ordinal)
			)
			.Select(project => (Wpf: project.RelativeDirectory, Avalonia: project.RelativeDirectory[..^".Wpf".Length] + ".Avalonia"))
			.Where(pair => HoldsSeam(pair.Wpf) || HoldsSeam(pair.Avalonia))
			.OrderBy(pair => pair.Wpf, StringComparer.Ordinal)
			.Select(pair => (pair.Wpf + "/", pair.Avalonia + "/", "AVALONIAEDIT"));
	}

	// A project folder that holds no seam has no C# file of its own when its source is linked from shared/, and the model rejects such a folder.
	private static IEnumerable<string> SeamsUnder(string root)
	{
		return HoldsSeam(root.TrimEnd('/'))
			? RepositoryModel.SourcePathsUnder(root).Where(path => path.EndsWith("Seam.cs", StringComparison.Ordinal))
			: [];
	}

	private static bool HoldsSeam(string projectFolder)
	{
		string directory = RepositoryPaths.Below(projectFolder.Split('/'));
		return Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*Seam.cs", SearchOption.AllDirectories).Any();
	}

	private static void Compare(string type, HashSet<string> wpf, HashSet<string> avalonia, List<string> violations)
	{
		foreach (string name in wpf.Except(avalonia, StringComparer.Ordinal).Order(StringComparer.Ordinal))
			Check(type, half: "Wpf", name, violations);

		foreach (string name in avalonia.Except(wpf, StringComparer.Ordinal).Order(StringComparer.Ordinal))
			Check(type, half: "Avalonia", name, violations);
	}

	private static void Check(string type, string half, string name, List<string> violations)
	{
		if (!s_differences.Allows($"{type}: {half} only: {name}"))
			violations.Add(s_differences.Rejection($"{type}: {half} only: {name}.", Guard));
	}

	/// <summary>The path of a seam below its engine root, with the engine word that ends the project folder replaced by a neutral word.</summary>
	private static string SeamKey(string path, string root, string engine)
	{
		string below = path[root.Length..];
		int slash = below.IndexOf('/', StringComparison.Ordinal);

		return slash > 0 && below[..slash].EndsWith("." + engine, StringComparison.Ordinal)
			? below[..(slash - engine.Length)] + "Engine" + below[slash..]
			: below;
	}

	/// <summary>The names of the members of a type in a file that code outside the type can reach: every one not declared private.</summary>
	private static HashSet<string> MemberNames(string path, string type, string[] symbols)
	{
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (
			TypeDeclarationSyntax declaration in RepositoryModel
				.Source(path)
				.Tree(symbols)
				.GetRoot()
				.DescendantNodes()
				.OfType<TypeDeclarationSyntax>()
		)
		{
			if (declaration.Identifier.ValueText != type)
				continue;

			foreach (MemberDeclarationSyntax member in declaration.Members.Where(IsReachable))
				names.Add(NameOf(member));
		}

		return names;
	}

	private static bool IsReachable(MemberDeclarationSyntax member)
	{
		return member is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
			&& member.Modifiers.Any(modifier =>
				modifier.IsKind(SyntaxKind.PublicKeyword)
				|| modifier.IsKind(SyntaxKind.InternalKeyword)
				|| modifier.IsKind(SyntaxKind.ProtectedKeyword)
			);
	}

	private static string NameOf(MemberDeclarationSyntax member)
	{
		return member switch
		{
			MethodDeclarationSyntax method => method.Identifier.Text,
			PropertyDeclarationSyntax property => property.Identifier.Text,
			EventDeclarationSyntax @event => @event.Identifier.Text,
			EventFieldDeclarationSyntax eventField => eventField.Declaration.Variables[0].Identifier.Text,
			FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.Text,
			IndexerDeclarationSyntax => "this[]",
			ConstructorDeclarationSyntax => ".ctor",
			_ => member.Kind().ToString(),
		};
	}
}
