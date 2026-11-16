using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A test class is sealed or abstract, or it is the base of another class, so a reader knows whether a class is a leaf.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class TestClassGuardTests
{
	[TestMethod]
	public void ATestClassIsSealedOrAbstractOrABaseClass()
	{
		List<(string Path, ClassDeclarationSyntax Class)> classes = [];

		foreach (string path in RepositoryModel.SourcePathsUnder("tests"))
		{
			foreach (SyntaxTree tree in RepositoryModel.Source(path).TreesOfEveryBranch([]))
			{
				foreach (ClassDeclarationSyntax declaration in tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
					classes.Add((path, declaration));
			}
		}

		// A class that another class derives from is a base class, whether or not it is a test class itself. A base is named as the deriving
		// class writes it, so it is matched by qualified name: a class of the same simple name in another namespace is a different class.
		Dictionary<string, HashSet<string>> importsByPath = ProjectImports();

		HashSet<string> bases = new(
			classes.SelectMany(entry => CandidateBaseNames(entry.Class, importsByPath.GetValueOrDefault(entry.Path) ?? [])),
			StringComparer.Ordinal
		);

		// A partial class states its attribute and its modifiers on any of its parts, so a class is judged by the union of its parts, and two
		// projects that name a class alike keep separate classes because their namespaces differ.
		IEnumerable<IGrouping<string, (string Path, ClassDeclarationSyntax Class)>> byType = classes.GroupBy(
			entry => QualifiedName(entry.Class),
			StringComparer.Ordinal
		);

		HashSet<string> violations = new(StringComparer.Ordinal);

		IGrouping<string, (string Path, ClassDeclarationSyntax Class)>[] testClasses =
		[
			.. byType.Where(group => group.Any(entry => IsTestClass(entry.Class))),
		];

		Assert.IsNotEmpty(
			testClasses,
			"The guard found no test class below 'tests', so it checks nothing. If the folder was renamed, update its name in the guard."
		);

		foreach (IGrouping<string, (string Path, ClassDeclarationSyntax Class)> group in testClasses)
		{
			bool isLeaf = group.Any(entry =>
				entry.Class.Modifiers.Any(SyntaxKind.SealedKeyword) || entry.Class.Modifiers.Any(SyntaxKind.AbstractKeyword)
			);

			if (!isLeaf && !bases.Contains(group.Key))
			{
				violations.Add(
					$"{group.First().Path}: {group.Key} is a test class that is neither sealed nor abstract, and no class derives from it. Seal it."
				);
			}
		}

		Assert.IsEmpty(
			violations,
			"Open test classes:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	/// <summary>
	/// The namespace, the enclosing types and the name of a class, so the parts of a partial class share one key.
	/// </summary>
	private static string QualifiedName(ClassDeclarationSyntax declaration)
	{
		IEnumerable<string> outer = declaration
			.Ancestors()
			.Where(node => node is BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax)
			.Reverse()
			.Select(node =>
				node is BaseNamespaceDeclarationSyntax container ? container.Name.ToString() : ((BaseTypeDeclarationSyntax)node).Identifier.ValueText
			);

		return string.Join('.', outer.Append(declaration.Identifier.ValueText));
	}

	/// <summary>
	/// The qualified names that each base of a class may stand for, as C# looks a name up: in the namespaces and types
	/// around the class, outward, and then in the namespaces its file and its project import.
	/// </summary>
	private static IEnumerable<string> CandidateBaseNames(ClassDeclarationSyntax declaration, IEnumerable<string> projectImports)
	{
		string[] around = [.. QualifiedName(declaration).Split('.')[..^1]];

		List<string> scopes = [string.Empty];

		for (int length = around.Length; length > 0; length--)
			scopes.Add(string.Join('.', around[..length]));

		IEnumerable<string> imports = declaration
			.SyntaxTree.GetRoot()
			.DescendantNodes()
			.OfType<UsingDirectiveSyntax>()
			.Where(directive => directive.Alias is null && directive.StaticKeyword.IsKind(SyntaxKind.None) && directive.Name is not null)
			.Select(directive => directive.Name!.ToString())
			.Concat(projectImports);

		foreach (BaseTypeSyntax baseType in declaration.BaseList?.Types ?? [])
		{
			string written = WrittenName(baseType.Type);

			foreach (string scope in scopes.Concat(imports))
				yield return scope.Length == 0 ? written : $"{scope}.{written}";
		}
	}

	/// <summary>
	/// For each file of a test project, the namespaces that apply to it without a <c>using</c>
	/// of its own: the global usings and the <c>Using</c> items of the projects that compile it.
	/// </summary>
	private static Dictionary<string, HashSet<string>> ProjectImports()
	{
		Dictionary<string, HashSet<string>> importsByPath = new(StringComparer.Ordinal);

		foreach (ProjectFile project in RepositoryModel.Projects.Where(project => project.IsTestProject))
		{
			HashSet<string> imports = new(StringComparer.Ordinal);

			foreach (
				string source in project.Sources.Where(source =>
					RepositoryModel.Source(source).Text.Contains("global using", StringComparison.Ordinal)
				)
			)
			{
				foreach (
					UsingDirectiveSyntax directive in RepositoryModel
						.Source(source)
						.Tree([.. project.DefineConstants])
						.GetRoot()
						.DescendantNodes()
						.OfType<UsingDirectiveSyntax>()
						.Where(directive => !directive.GlobalKeyword.IsKind(SyntaxKind.None) && directive.Alias is null && directive.Name is not null)
				)
				{
					imports.Add(directive.Name!.ToString());
				}
			}

			foreach (string include in project.Document.Descendants("Using").Select(item => (string?)item.Attribute("Include")).OfType<string>())
				imports.Add(include);

			foreach (string source in project.Sources)
			{
				if (!importsByPath.TryGetValue(source, out HashSet<string>? known))
					importsByPath[source] = known = new HashSet<string>(StringComparer.Ordinal);

				known.UnionWith(imports);
			}
		}

		return importsByPath;
	}

	/// <summary>
	/// Reports whether a class carries a <c>[TestClass]</c> attribute, or a derived one such as the Avalonia host's.
	/// </summary>
	private static bool IsTestClass(ClassDeclarationSyntax declaration)
	{
		return declaration
			.AttributeLists.SelectMany(list => list.Attributes)
			.Select(attribute => SimpleName(attribute.Name))
			.Any(name => name.EndsWith("TestClass", StringComparison.Ordinal) || name.EndsWith("TestClassAttribute", StringComparison.Ordinal));
	}

	/// <summary>
	/// A possibly qualified type name as written, without its type arguments, such as <c>Ns.Base</c>
	/// from <c>Ns.Base&lt;T&gt;</c>.
	/// </summary>
	private static string WrittenName(TypeSyntax type)
	{
		return type switch
		{
			QualifiedNameSyntax qualified => WrittenName(qualified.Left) + "." + WrittenName(qualified.Right),
			AliasQualifiedNameSyntax aliased => WrittenName(aliased.Name),
			SimpleNameSyntax simple => simple.Identifier.ValueText,
			_ => type.ToString(),
		};
	}

	/// <summary>
	/// The last name of a possibly qualified or generic type, such as <c>Base</c> from <c>Ns.Base&lt;T&gt;</c>.
	/// </summary>
	private static string SimpleName(TypeSyntax type)
	{
		return type switch
		{
			QualifiedNameSyntax qualified => SimpleName(qualified.Right),
			AliasQualifiedNameSyntax aliased => SimpleName(aliased.Name),
			SimpleNameSyntax simple => simple.Identifier.ValueText,
			_ => type.ToString(),
		};
	}
}
