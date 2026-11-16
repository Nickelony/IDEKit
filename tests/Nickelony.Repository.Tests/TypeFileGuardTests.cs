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
/// A source file of a library holds one top-level type unless its types form one of the groups
/// that CONVENTIONS.md allows, so unrelated types never share a file and a reader finds a type by its file name.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class TypeFileGuardTests
{
	private const string Guard = nameof(TypeFileGuardTests);

	private const string ProtocolFolder = "src/Lsp/Nickelony.Lsp.Protocol/";

	private static readonly string[] s_wireSuffixes = ["Params", "Payload", "Response"];

	// A file with several top-level types that follow no structural form, keyed by the path, with the form of rule C9 that the file follows.
	private static readonly AllowList s_groupFiles = new(
		"type groups",

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/Coordination/Collaborators/LeasedOperationDescriptor.cs",
			"A type with the enum that describes one of its members, the release mode of a delete lease."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents/DocumentIdentity.cs",
			"The key of a document instance and the identity of a request, which adds the document id and the version to that key, and which change together."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents/DocumentMutation.cs",
			"The requests, the outcome and the result of the replace and discard operations, which share one outcome and one result."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Store/Gating/OperationBegin.cs",
			"The outcome, the pre-gate outcome and the result of beginning one operation, which the result reports together."
		),

		(
			"src/CodeKit/Markdown/Nickelony.CodeKit.Markdown/Model/MarkdownBlock.cs",
			"A closed record hierarchy of the block model, with the item, row and cell records that a list and a table hold and the alignment of a column."
		),

		(
			"src/CodeKit/Markdown/Nickelony.CodeKit.Markdown/Planning/MarkdownBlockPlan.cs",
			"A closed record hierarchy of the block plans, with the item, row and cell plans that a list and a table hold."
		)
	);

	[TestMethod]
	public void AFileHoldsOneTopLevelTypeOrAGroupThatTheConventionsAllow()
	{
		Dictionary<string, IReadOnlyList<TopLevelType>> files = new(StringComparer.Ordinal);

		foreach (ProductFile file in ProductSyntax.Files())
		{
			if (files.ContainsKey(file.Path))
				continue;

			files[file.Path] =
			[
				.. file
					.Root.DescendantNodes()
					.Where(node =>
						node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax
						&& node.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax
					)
					.Select(Describe),
			];
		}

		Assert.IsNotEmpty(files, "No library project compiles a source file, so the guard checks nothing.");

		List<string> violations = [];

		foreach (
			(string path, IReadOnlyList<TopLevelType> types) in files
				.Where(pair => pair.Value.Count > 1)
				.OrderBy(pair => pair.Key, StringComparer.Ordinal)
		)
		{
			if (IsWireGroup(path, types) || IsHierarchy(types) || IsNamedAfterOneStem(path, types) || s_groupFiles.Allows(path))
				continue;

			violations.Add(
				s_groupFiles.Rejection(
					$"{path} declares {types.Count} top-level types ({string.Join(", ", types.Select(type => type.Name))}) that are no wire group, no closed hierarchy and share no name stem. Give each type its file, or list the file with the form of rule C9 that it follows.",
					Guard
				)
			);
		}

		violations.AddRange(s_groupFiles.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Files with several top-level types:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	// A record of the wire model with the records of its nested JSON objects, a request and its response.
	private static bool IsWireGroup(string path, IReadOnlyList<TopLevelType> types)
	{
		return path.StartsWith(ProtocolFolder, StringComparison.Ordinal)
			&& types.All(type => s_wireSuffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal)));
	}

	// A closed hierarchy: each type after the first derives from a type of the file, and an enum describes a member of one of them.
	private static bool IsHierarchy(IReadOnlyList<TopLevelType> types)
	{
		HashSet<string> names = [.. types.Select(type => type.Name)];
		TopLevelType[] derived = [.. types.Skip(1).Where(type => !type.IsEnum)];

		return derived.Length > 0 && derived.All(type => type.Bases.Any(names.Contains));
	}

	// The request, result and outcome of one operation, or a type with the enum or issue record of one of its members: every name starts with a
	// stem of two or more words, and so does the file name.
	private static bool IsNamedAfterOneStem(string path, IReadOnlyList<TopLevelType> types)
	{
		string stem = CommonWordPrefix([.. types.Select(type => type.Name)]);
		return stem.Count(char.IsUpper) >= 2 && Path.GetFileNameWithoutExtension(path).StartsWith(stem, StringComparison.Ordinal);
	}

	/// <summary>The longest prefix that every name shares and that ends at the end of a word in every name.</summary>
	private static string CommonWordPrefix(string[] names)
	{
		string prefix = names[0];

		foreach (string name in names.Skip(1))
		{
			int length = 0;

			while (length < prefix.Length && length < name.Length && prefix[length] == name[length])
				length++;

			prefix = prefix[..length];
		}

		while (prefix.Length > 0 && !names.All(name => name.Length == prefix.Length || char.IsUpper(name[prefix.Length])))
			prefix = prefix[..^1];

		return prefix;
	}

	private static TopLevelType Describe(SyntaxNode node)
	{
		return node switch
		{
			EnumDeclarationSyntax declaration => new TopLevelType(declaration.Identifier.ValueText, IsEnum: true, Bases: []),

			TypeDeclarationSyntax declaration => new TopLevelType(
				declaration.Identifier.ValueText,
				IsEnum: false,
				Bases: [.. declaration.BaseList?.Types.Select(type => BaseName(type.Type)) ?? []]
			),

			DelegateDeclarationSyntax declaration => new TopLevelType(declaration.Identifier.ValueText, IsEnum: false, Bases: []),
			_ => new TopLevelType(((BaseTypeDeclarationSyntax)node).Identifier.ValueText, IsEnum: false, Bases: []),
		};
	}

	private static string BaseName(TypeSyntax type)
	{
		return type switch
		{
			QualifiedNameSyntax qualified => BaseName(qualified.Right),
			SimpleNameSyntax simple => simple.Identifier.ValueText,
			_ => type.ToString(),
		};
	}

	private sealed record TopLevelType(string Name, bool IsEnum, IReadOnlyList<string> Bases);
}
