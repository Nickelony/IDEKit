using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A library references the projects whose types its code uses and no others, so a reference list shows what a package
/// builds on and a package that stops using a dependency drops it.
/// </summary>
/// <remarks>
/// A <c>using</c> directive, a global using and a project <c>Using</c> item make a namespace visible and count
/// as no use: a type of the namespace has to appear in code, qualified by its namespace or found through a namespace
/// that the file sees.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class ReferenceUsageGuardTests
{
	private const string Guard = nameof(ReferenceUsageGuardTests);

	// A reference that a library declares and its source does not use, or a project whose type it uses without a reference, keyed
	// "{project} references {project}" or "{project} names {project}", both below the Nickelony. prefix.
	private static readonly AllowList s_knownMismatches = new(
		"reference mismatches",

		(
			"Toolkit.MessageBox.Wpf references Toolkit.SpacedPanels.Wpf",
			"The default template of the message box spells its stacks in XAML, which this C# reading does not see."
		),

		(
			"CodeKit.Markdown.Avalonia references Toolkit.Theming.Avalonia",
			"The theme file of the renderer keys its HighContrast variant by ThemeVariantResolver in XAML, which this C# reading does not see."
		),

		(
			"CodeKit.Documents.Views.FileOperations names CodeKit.Documents",
			"Only Documents.Views references the store, so the package reaches the requests and results of the documents through the coordinator that Documents.Views exposes, and it reads the failure type of CodeKit.Documents.Failures that those results carry."
		)
	);

	[TestMethod]
	public void ALibraryReferencesEachProjectWhoseTypeItUsesAndNoOther()
	{
		ILookup<string, ProductFile> files = ProductSyntax.Files().ToLookup(file => file.Project.Name, StringComparer.Ordinal);
		IReadOnlyList<ProjectFile> libraries = [.. RepositoryModel.SourceProjects];

		PublicType[] publicTypes = [.. libraries.SelectMany(library => PublicTypes(library, files[library.Name]))];
		ILookup<string, PublicType> typesByName = publicTypes.ToLookup(type => type.Name, StringComparer.Ordinal);

		ILookup<string, PublicType> typesByExtensionMethod = publicTypes
			.SelectMany(type => type.ExtensionMethods.Select(method => (Method: method, Type: type)))
			.ToLookup(pair => pair.Method, pair => pair.Type, StringComparer.Ordinal);

		List<string> violations = [];

		int usedTypes = 0;
		int declaredReferences = 0;

		foreach (ProjectFile library in libraries)
		{
			HashSet<PublicType> used = UsedTypes(library, files: files[library.Name], typesByName, typesByExtensionMethod);
			HashSet<string> usedProjects = new(StringComparer.Ordinal);

			usedTypes += used.Count;
			declaredReferences += library.ProjectReferences.Count;

			// Two projects may declare the same type name in one namespace, such as the twins of two engines, and a reference to either serves.
			var declaring = used.GroupBy(type => (type.Namespace, type.Name))
				.Select(group =>
					(
						group.Key.Name,
						Projects: group.Select(type => type.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
					)
				)
				.ToList();

			foreach (
				IGrouping<string, (string Name, string[] Projects)> group in declaring.GroupBy(
					item => string.Join(" or ", item.Projects),
					StringComparer.Ordinal
				)
			)
			{
				string[] projects = group.First().Projects;
				string[] referenced = [.. projects.Where(project => library.ProjectReferences.Contains(project, StringComparer.Ordinal))];

				if (referenced.Length > 0)
				{
					usedProjects.UnionWith(referenced);
					continue;
				}

				string key = $"{Short(library.Name)} names {string.Join(" or ", projects.Select(Short))}";

				if (!s_knownMismatches.Allows(key))
				{
					string names = string.Join(", ", group.Select(item => item.Name).Order(StringComparer.Ordinal).Take(3));

					violations.Add(
						s_knownMismatches.Rejection($"{library.RelativePath}: uses {names} of {group.Key} without referencing it.", Guard)
					);
				}
			}

			foreach (string reference in library.ProjectReferences.Where(reference => !usedProjects.Contains(reference)))
			{
				string key = $"{Short(library.Name)} references {Short(reference)}";

				if (!s_knownMismatches.Allows(key))
				{
					violations.Add(
						s_knownMismatches.Rejection($"{library.RelativePath}: references '{reference}' and uses none of its types.", Guard)
					);
				}
			}
		}

		violations.AddRange(s_knownMismatches.UnmatchedMessages(Guard));

		Assert.IsGreaterThan(0, usedTypes, "The guard found no type of another project used in code, so it checks nothing.");
		Assert.IsGreaterThan(0, declaredReferences, "The guard found no project reference of a library, so it checks nothing.");

		Assert.IsEmpty(violations, "Declared and used references differ:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	private static string Short(string project) => project["Nickelony.".Length..];

	/// <summary>
	/// The public types of other libraries that the files of a library use: a name that resolves through a namespace
	/// the file sees, or one that a qualifier makes explicit, and a call of an extension method that a visible
	/// namespace holds.
	/// </summary>
	private static HashSet<PublicType> UsedTypes(
		ProjectFile library,
		IEnumerable<ProductFile> files,
		ILookup<string, PublicType> typesByName,
		ILookup<string, PublicType> typesByExtensionMethod
	)
	{
		ProductFile[] sources = [.. files];
		HashSet<string> projectImports = ProjectImports(library, sources);

		// A name the library declares itself resolves to its own type through an enclosing namespace, so an unqualified match is no use of another project.
		HashSet<string> ownNames = new(
			sources.SelectMany(source =>
				source
					.Root.DescendantNodes()
					.Select(node =>
						node switch
						{
							BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
							DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
							_ => null,
						}
					)
					.OfType<string>()
			),

			StringComparer.Ordinal
		);

		HashSet<PublicType> used = [];

		foreach (ProductFile source in sources)
		{
			HashSet<string> enclosing = EnclosingNamespaces(source.Root);

			HashSet<string> visible =
			[
				.. enclosing,
				.. projectImports,

				.. source
					.Root.DescendantNodes()
					.OfType<UsingDirectiveSyntax>()
					.Where(directive => directive.StaticKeyword.IsKind(SyntaxKind.None) && directive.Alias is null && directive.Name is not null)
					.Select(directive => directive.Name!.ToString()),
			];

			// A using directive only makes a namespace visible, so the walk leaves the names inside it out.
			foreach (SyntaxToken token in source.Root.DescendantTokens(node => node is not UsingDirectiveSyntax))
			{
				// A declaration names a member of the library itself, so only a name written where a type or a namespace is used counts.
				if (!token.IsKind(SyntaxKind.IdentifierToken) || token.Parent is not SimpleNameSyntax node)
					continue;

				string? qualifier = QualifierOf(node);

				foreach (PublicType type in typesByName[token.ValueText].Concat(typesByName[token.ValueText + "Attribute"]))
				{
					if (type.Project == library.Name)
						continue;

					bool resolved = qualifier is null
						? visible.Contains(type.Namespace) && !ownNames.Contains(token.ValueText)
						: type.Namespace == qualifier || enclosing.Any(name => type.Namespace == $"{name}.{qualifier}");

					if (resolved)
						used.Add(type);
				}
			}

			foreach (InvocationExpressionSyntax call in source.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
			{
				string? method = call.Expression switch
				{
					MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
					MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
					_ => null,
				};

				if (method is null)
					continue;

				// An extension method is called as a member of its first argument, so the call never names the static class that holds it.
				foreach (PublicType type in typesByExtensionMethod[method])
				{
					if (type.Project != library.Name && visible.Contains(type.Namespace))
						used.Add(type);
				}
			}
		}

		return used;
	}

	/// <summary>
	/// The namespaces that every file of a library sees: its global usings and the <c>Using</c> items
	/// of its project file.
	/// </summary>
	private static HashSet<string> ProjectImports(ProjectFile library, IEnumerable<ProductFile> sources)
	{
		HashSet<string> imports = new(StringComparer.Ordinal);

		foreach (ProductFile source in sources)
		{
			foreach (UsingDirectiveSyntax directive in source.Root.DescendantNodes().OfType<UsingDirectiveSyntax>())
			{
				if (
					!directive.GlobalKeyword.IsKind(SyntaxKind.None)
					&& directive.StaticKeyword.IsKind(SyntaxKind.None)
					&& directive.Alias is null
					&& directive.Name is not null
				)
				{
					imports.Add(directive.Name.ToString());
				}
			}
		}

		foreach (XElement item in library.Document.Descendants("Using"))
		{
			if (item.Attribute("Include")?.Value is { } include && item.Attribute("Static") is null && item.Attribute("Alias") is null)
				imports.Add(include);
		}

		return imports;
	}

	/// <summary>
	/// The namespaces a file declares and the ones around them, because a file sees the types of every enclosing
	/// namespace without a using.
	/// </summary>
	private static HashSet<string> EnclosingNamespaces(SyntaxNode root)
	{
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (BaseNamespaceDeclarationSyntax declaration in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
		{
			for (
				string name = declaration.Name.ToString();
				name.Length > 0;
				name = name.Contains('.', StringComparison.Ordinal) ? name[..name.LastIndexOf('.')] : string.Empty
			)
			{
				names.Add(name);
			}
		}

		return names;
	}

	/// <summary>
	/// The text left of a name written as <c>A.B.Name</c>, or <see langword="null"/> for a name that stands alone.
	/// </summary>
	private static string? QualifierOf(SyntaxNode name)
	{
		SyntaxNode? left = name.Parent switch
		{
			QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
			MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
			_ => null,
		};

		return left?.ToString().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("global::", string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// The public types that a library declares at the top level of a namespace, once each, with the extension methods
	/// of all their parts.
	/// </summary>
	private static IEnumerable<PublicType> PublicTypes(ProjectFile library, IEnumerable<ProductFile> files)
	{
		Dictionary<(string Namespace, string Name), PublicType> types = [];

		foreach (ProductFile file in files)
		{
			foreach (BaseNamespaceDeclarationSyntax declaration in file.Root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
			{
				foreach (MemberDeclarationSyntax member in declaration.Members.Where(member => member.Modifiers.Any(SyntaxKind.PublicKeyword)))
				{
					string? name = member switch
					{
						BaseTypeDeclarationSyntax declared => declared.Identifier.ValueText,
						DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
						_ => null,
					};

					if (name is null)
						continue;

					string @namespace = declaration.Name.ToString();

					if (!types.TryGetValue((@namespace, name), out PublicType? type))
					{
						type = new PublicType(@namespace, name, Project: library.Name, ExtensionMethods: []);
						types.Add((@namespace, name), type);
					}

					type.ExtensionMethods.UnionWith(ExtensionMethodNames(member));
				}
			}
		}

		return types.Values;
	}

	/// <summary>
	/// The names of the extension methods that a static class declares, or none for any other member.
	/// </summary>
	private static IEnumerable<string> ExtensionMethodNames(MemberDeclarationSyntax member)
	{
		if (member is not ClassDeclarationSyntax declaration || !declaration.Modifiers.Any(SyntaxKind.StaticKeyword))
			return [];

		return declaration
			.Members.OfType<MethodDeclarationSyntax>()
			.Where(method => method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true)
			.Select(method => method.Identifier.ValueText);
	}

	private sealed record PublicType(string Namespace, string Name, string Project, HashSet<string> ExtensionMethods);
}
