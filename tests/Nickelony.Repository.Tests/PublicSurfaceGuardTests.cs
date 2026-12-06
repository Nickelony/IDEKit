using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A public type of a library ships with a consumer or a row, so the public surface holds nothing that nothing produces
/// or reads.
/// </summary>
/// <remarks>
/// A consumer is another library of the repository or a sample host that names the type in code.
/// A row gives the adopter, the extension call, the wire record or the host scenario that needs the type.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class PublicSurfaceGuardTests
{
	private const string Guard = nameof(PublicSurfaceGuardTests);

	private const string AdopterKey = "adopter:";
	private const string ExtensionKey = "extension:";
	private const string WireKey = "wire:";
	private const string ScenarioKey = "scenario:";

	// The reason of an unconsumed type opens with one key, and the key claims:
	// adopter - a host outside the repository names the type in code, which a grep of that host confirms.
	// extension - the type holds extension methods that no library or sample of the repository calls.
	// wire - the type is a record of the protocol wire model that a host reads through a Client event or a request result, or that a server writes.
	// scenario - a host that does the thing the reason names needs the type, and the reason ends with the page of docs/ that names the type,
	// written in parentheses.
	private static readonly string[] s_reasonKeys = [AdopterKey, ExtensionKey, WireKey, ScenarioKey];

	[TestMethod]
	public void EveryPublicTypeHasAConsumerOrARow()
	{
		List<string> violations = [];
		IReadOnlyList<ProjectFile> libraries = [.. RepositoryModel.SourceProjects];

		// A sample host consumes the public surface of the libraries it references the way another library does.
		IReadOnlyList<ProjectFile> candidates = [.. libraries, .. RepositoryModel.SampleProjects];

		var reaches = candidates.ToDictionary(candidate => candidate.Name, Reach, StringComparer.Ordinal);
		var uses = candidates.ToDictionary(candidate => candidate.Name, ReadUse, StringComparer.Ordinal);

		int publicTypes = 0;

		foreach (ProjectFile library in libraries)
		{
			ProjectFile[] consumers = [.. candidates.Where(other => other.Name != library.Name && reaches[other.Name].Contains(library.Name))];

			foreach (PublicType type in PublicTypes(library))
			{
				publicTypes++;

				bool used = consumers.Any(consumer => uses[consumer.Name].Names(type));

				if (!used && !s_unconsumedTypes.Allows($"{Short(library.Name)}: {type.Name}"))
				{
					violations.Add(
						s_unconsumedTypes.Rejection(
							$"{Short(library.Name)}: {type.Name} is public, and no library or sample that references {library.Name} names it in code. Give it a consumer, make it internal, or add a row whose reason starts with a key.",
							Guard
						)
					);
				}
			}
		}

		violations.AddRange(s_unconsumedTypes.UnmatchedMessages(Guard));

		Assert.IsGreaterThan(0, publicTypes, "No library declares a public type, so the guard checks nothing.");

		Assert.IsEmpty(violations, "Public types without a consumer:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void EveryPublicTypeIsNamedByATestOfItsPackageOrHasARow()
	{
		List<string> violations = [];
		int publicTypes = 0;

		// A test project that references a library, directly or through other projects, tests the types of that library that it names.
		ProjectFile[] testProjects = [.. RepositoryModel.Projects.Where(project => project.IsTestProject)];

		Dictionary<string, ProjectUse> testUses = testProjects.ToDictionary(project => project.Name, ReadUse, StringComparer.Ordinal);
		Dictionary<string, HashSet<string>> testReaches = testProjects.ToDictionary(project => project.Name, Reach, StringComparer.Ordinal);

		foreach (ProjectFile library in RepositoryModel.SourceProjects)
		{
			ProjectFile[] testers = [.. testProjects.Where(project => testReaches[project.Name].Contains(library.Name))];

			foreach (PublicType type in PublicTypes(library))
			{
				publicTypes++;

				if (!testers.Any(tester => testUses[tester.Name].Names(type)) && !s_untestedTypes.Allows($"{Short(library.Name)}: {type.Name}"))
				{
					violations.Add(
						s_untestedTypes.Rejection(
							$"{Short(library.Name)}: {type.Name} is public, and no test project that references {library.Name} names it in code. Test it, make it internal, or add a row with the test that covers it.",
							Guard
						)
					);
				}
			}
		}

		violations.AddRange(s_untestedTypes.UnmatchedMessages(Guard));

		Assert.IsGreaterThan(0, publicTypes, "No library declares a public type, so the guard checks nothing.");

		Assert.IsEmpty(violations, "Public types without a test:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void EveryReasonOfAnUnconsumedTypeStartsWithAKeyThatTheTypeSupports()
	{
		List<string> violations = [];

		Dictionary<string, (PublicType Type, string Project)> declared = new(StringComparer.Ordinal);

		foreach (ProjectFile library in RepositoryModel.SourceProjects)
		{
			foreach (PublicType type in PublicTypes(library))
				declared[$"{Short(library.Name)}: {type.Name}"] = (type, library.Name);
		}

		foreach ((string entry, string reason) in s_unconsumedTypes.Reasons.OrderBy(row => row.Key, StringComparer.Ordinal))
		{
			string? key = s_reasonKeys.FirstOrDefault(candidate => reason.StartsWith(candidate, StringComparison.Ordinal));

			if (key is null)
			{
				violations.Add(
					$"The reason of '{entry}' starts with none of {string.Join(", ", s_reasonKeys)}. Start it with the key that says why the type stays public."
				);

				continue;
			}

			if (!declared.TryGetValue(entry, out (PublicType Type, string Project) found))
				continue;

			if (key == ExtensionKey && found.Type.ExtensionMethods.Count == 0)
				violations.Add($"The reason of '{entry}' starts with {ExtensionKey}, and the type declares no extension method.");

			if (key == WireKey && found.Project != "Nickelony.Lsp.Protocol")
				violations.Add($"The reason of '{entry}' starts with {WireKey}, and the type is not in the protocol package.");
		}

		Assert.IsEmpty(violations, "Reasons without a supported key:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void EveryScenarioReasonEndsWithAPageOfTheDocsThatNamesTheType()
	{
		List<string> violations = [];
		Dictionary<string, string> pages = new(StringComparer.Ordinal);
		int scenarios = 0;

		foreach ((string entry, string reason) in s_unconsumedTypes.Reasons.OrderBy(row => row.Key, StringComparer.Ordinal))
		{
			if (!reason.StartsWith(ScenarioKey, StringComparison.Ordinal))
				continue;

			scenarios++;

			string type = entry[(entry.IndexOf(": ", StringComparison.Ordinal) + 2)..];
			Match closing = ClosingPage().Match(reason);

			if (!closing.Success)
			{
				violations.Add(
					$"The reason of '{entry}' starts with {ScenarioKey} and does not end with the page of docs/ that names the type. End it with the page in parentheses, such as (ClientGuide)."
				);

				continue;
			}

			string page = closing.Groups["page"].Value;
			string path = RepositoryPaths.Below("docs", page + ".md");

			if (!File.Exists(path))
			{
				violations.Add($"The reason of '{entry}' ends with ({page}), and docs/{page}.md does not exist.");
				continue;
			}

			if (!pages.TryGetValue(page, out string? text))
			{
				text = File.ReadAllText(path);
				pages[page] = text;
			}

			if (!Regex.IsMatch(text, $@"(?<![A-Za-z0-9_]){Regex.Escape(type)}(?![A-Za-z0-9_])", RegexOptions.CultureInvariant))
			{
				violations.Add(
					$"The reason of '{entry}' ends with ({page}), and docs/{page}.md does not name {type}. Describe the scenario on that page, or end the reason with the page that does."
				);
			}
		}

		Assert.IsGreaterThan(0, scenarios, "No unconsumed type carries a scenario reason, so the guard checks nothing.");

		Assert.IsEmpty(
			violations,
			"Scenario reasons without a page that names the type:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	private static string Short(string project) => project["Nickelony.".Length..];

	/// <summary>
	/// The projects that a project reaches through its project references, directly or through other projects.
	/// </summary>
	private static HashSet<string> Reach(ProjectFile project)
	{
		HashSet<string> reached = new(StringComparer.Ordinal);
		Stack<string> pending = new(project.ProjectReferences);

		while (pending.Count > 0)
		{
			string current = pending.Pop();

			if (!reached.Add(current))
				continue;

			foreach (string next in RepositoryModel.Project(current).ProjectReferences)
				pending.Push(next);
		}

		return reached;
	}

	/// <summary>
	/// The public types and delegates a project declares at the top level of a file
	/// under its own symbols, once each, with the extension methods of all their parts. A block of another engine's
	/// symbol declares no type of this project.
	/// </summary>
	private static IReadOnlyList<PublicType> PublicTypes(ProjectFile project)
	{
		Dictionary<string, PublicType> types = new(StringComparer.Ordinal);

		foreach (string path in project.Sources)
		{
			SyntaxTree tree = RepositoryModel.Source(path).Tree([.. project.DefineConstants]);

			foreach (MemberDeclarationSyntax type in TypeDeclarations(tree.GetRoot()))
			{
				if (type.Parent is not BaseNamespaceDeclarationSyntax @namespace || !type.Modifiers.Any(SyntaxKind.PublicKeyword))
					continue;

				string name = DeclaredName(type);
				string key = $"{@namespace.Name}.{name}";

				if (types.TryGetValue(key, out PublicType? existing))
					existing.ExtensionMethods.UnionWith(ExtensionMethodNames(type));
				else
					types.Add(key, new PublicType(name, @namespace.Name.ToString(), ExtensionMethodNames(type)));
			}
		}

		return [.. types.Values];
	}

	/// <summary>The types and the delegates that a tree declares, at any depth.</summary>
	private static IEnumerable<MemberDeclarationSyntax> TypeDeclarations(SyntaxNode root) =>
		root.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(node => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax);

	/// <summary>The name of a type or a delegate that a file declares.</summary>
	private static string DeclaredName(MemberDeclarationSyntax declaration) =>
		declaration switch
		{
			BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
			DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
			_ => throw new ArgumentException("The declaration is neither a type nor a delegate.", nameof(declaration)),
		};

	/// <summary>The names of the extension methods that a static class declares, or none for any other type.</summary>
	private static HashSet<string> ExtensionMethodNames(MemberDeclarationSyntax type)
	{
		if (type is not ClassDeclarationSyntax declaration || !declaration.Modifiers.Any(SyntaxKind.StaticKeyword))
			return [];

		return new HashSet<string>(
			declaration
				.Members.OfType<MethodDeclarationSyntax>()
				.Where(method => method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true)
				.Select(method => method.Identifier.ValueText),

			StringComparer.Ordinal
		);
	}

	/// <summary>What the files of a project name in code, and which namespaces each of them sees.</summary>
	private static ProjectUse ReadUse(ProjectFile project)
	{
		// A global using, or a Using item of the project file, applies to every file of the project.
		HashSet<string> projectImports = new(StringComparer.Ordinal);
		List<FileUse> files = [];

		foreach (string path in project.Sources)
		{
			SourceFile source = RepositoryModel.Source(path);

			foreach (SyntaxTree tree in source.TreesOfEveryBranch(project.DefineConstants))
			{
				SyntaxNode root = tree.GetRoot();

				HashSet<string> tokens = new(
					root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken)).Select(token => token.ValueText),
					StringComparer.Ordinal
				);

				HashSet<string> declared = new(
					TypeDeclarations(root).Select(DeclaredName),
					StringComparer.Ordinal
				);

				// An extension method is called as a member of its first argument, so the call never names the static class that holds it.
				HashSet<string> calledMembers = new(
					root.DescendantNodes()
						.OfType<InvocationExpressionSyntax>()
						.Select(call =>
							call.Expression switch
							{
								MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
								MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
								_ => null,
							}
						)
						.OfType<string>(),

					StringComparer.Ordinal
				);

				HashSet<string> visible = new(StringComparer.Ordinal);
				HashSet<string> enclosing = new(StringComparer.Ordinal);

				foreach (UsingDirectiveSyntax directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
				{
					string? name = directive.Name?.ToString();

					if (name is null || !directive.StaticKeyword.IsKind(SyntaxKind.None))
						continue;

					visible.Add(name);

					if (!directive.GlobalKeyword.IsKind(SyntaxKind.None))
						projectImports.Add(name);
				}

				foreach (BaseNamespaceDeclarationSyntax @namespace in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
				{
					// A file inside A.B.C sees the types of A.B.C, A.B and A without a using.
					for (
						string name = @namespace.Name.ToString();
						name.Length > 0;
						name = name.Contains('.', StringComparison.Ordinal) ? name[..name.LastIndexOf('.')] : string.Empty
					)
					{
						visible.Add(name);
						enclosing.Add(name);
					}
				}

				files.Add(new FileUse(Text: source.Text, tokens, declared, calledMembers, visible, enclosing));
			}
		}

		var document = System.Xml.Linq.XDocument.Load(RepositoryPaths.Below(project.RelativePath.Split('/')));

		foreach (string include in document.Descendants("Using").Select(item => (string?)item.Attribute("Include")).OfType<string>())
			projectImports.Add(include);

		return new ProjectUse(files, projectImports);
	}

	private sealed record PublicType(string Name, string Namespace, HashSet<string> ExtensionMethods);

	// A file inside A.B resolves B.C.T as a name relative to A, so a type of A.B.C is named by C.T when the file sits in A.
	private static bool QualifiedFromEnclosing(FileUse file, PublicType type)
	{
		foreach (string enclosing in file.Enclosing)
		{
			if (
				type.Namespace.StartsWith(enclosing + ".", StringComparison.Ordinal)
				&& file.Text.Contains($"{type.Namespace[(enclosing.Length + 1)..]}.{type.Name}", StringComparison.Ordinal)
			)
			{
				return true;
			}
		}

		return false;
	}

	private sealed record FileUse(
		string Text,
		HashSet<string> Tokens,
		HashSet<string> Declared,
		HashSet<string> CalledMembers,
		HashSet<string> Visible,
		HashSet<string> Enclosing
	);

	// The page of docs/ that a scenario reason closes with: "(ClientGuide)." names docs/ClientGuide.md.
	[GeneratedRegex(@"\((?<page>[A-Za-z0-9]+)\)\.$", RegexOptions.CultureInvariant)]
	private static partial Regex ClosingPage();

	private sealed record ProjectUse(List<FileUse> Files, HashSet<string> Imports)
	{
		/// <summary>
		/// Reports whether a file of the project, without declaring the type, names it through a namespace
		/// that it sees, qualifies it with the part of its namespace below an enclosing namespace of the file,
		/// or calls one of the extension methods that it holds as a member of an expression.
		/// </summary>
		/// <remarks>
		/// The extension match is by method name, so a call of another method of the same name counts as a use.
		/// </remarks>
		internal bool Names(PublicType type)
		{
			return Files.Any(file =>
			{
				if (file.Declared.Contains(type.Name))
					return false;

				bool sees = file.Visible.Contains(type.Namespace) || Imports.Contains(type.Namespace);

				bool namesClass =
					file.Tokens.Contains(type.Name)
					&& (sees || file.Text.Contains($"{type.Namespace}.{type.Name}", StringComparison.Ordinal) || QualifiedFromEnclosing(file, type));

				return namesClass || (sees && file.CalledMembers.Overlaps(type.ExtensionMethods));
			});
		}
	}
}
