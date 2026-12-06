using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Every public interface and every public enum of the library states its growth route in its remarks.
/// </summary>
/// <remarks>
/// An interface says how a member added after 1.0 arrives, and an enum says whether it can grow, which tells a host
/// whether a <c>switch</c> over it keeps a default branch. The guard looks for a route clause, such as "can grow" or
/// "as default interface members", and not for a bare noun, so a remark that mentions a closed popup or a default
/// interface member in passing is no route. The pin tests read inline sources.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class GrowthRouteGuardTests
{
	private const string Guard = nameof(GrowthRouteGuardTests);

	// The wordings of an interface route, matched ignoring case and the wrap of the lines. An interface grows by a default
	// interface member, or by a sibling interface that the library reads with a type test.
	private static readonly string[] s_interfacePhrases =
	[
		"as default interface members",
		"by a default interface member",
		"arrives as a sibling interface",
		"comes with a default implementation",
		"arrives with a default",
	];

	// The wordings of an enum route: that it can grow, or that its set is closed, in the forms the tree already uses.
	private static readonly string[] s_enumPhrases =
	[
		"can grow",
		"may grow",
		"does not grow",
		"set is closed",
		"vocabulary is closed",
		"and is closed",
		"keeps a default branch",
		"no default branch",
		"no other default branch",
		"needs no branch",
		"release can add",
		"release may add",
		"joins as a new member",
	];

	// A public interface or enum whose remarks state no route, keyed "{path}: {type}".
	private static readonly AllowList s_withoutRoute = new("types without a growth route");

	[TestMethod]
	public void APublicInterfaceStatesHowItGrows()
	{
		List<string> violations = ViolationsOf<InterfaceDeclarationSyntax>(
			s_interfacePhrases,
			"interface",
			"End its <remarks> with one sentence that says how a member added after 1.0 arrives: as a default interface member, or by the route that ArchitectureEvolutionGuide.md names."
		);

		Assert.IsEmpty(violations, "Public interfaces:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void APublicEnumStatesWhetherItCanGrow()
	{
		List<string> violations = ViolationsOf<EnumDeclarationSyntax>(
			s_enumPhrases,
			"enum",
			"End its <remarks> with one sentence that says whether the enum can grow, or that its set is closed, as ArchitectureEvolutionGuide.md describes."
		);

		Assert.IsEmpty(violations, "Public enums:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ASentenceOfTheRemarksIsARoute()
	{
		const string Source = """
			/// <summary>Provides items.</summary>
			/// <remarks>
			/// Members added after 1.0 arrive as default
			/// interface members, so an implementation keeps compiling.
			/// </remarks>
			public interface IProvider { }

			/// <summary>Names how a call ended.</summary>
			/// <remarks>
			/// <para>An explanation.</para>
			/// <para>The enum can grow as a call learns another way to end, so a host that switches over it keeps a default branch.</para>
			/// </remarks>
			public enum CallOutcome { Unknown = 0 }

			/// <summary>Names a direction.</summary>
			/// <remarks>The set is closed because a direction is left or right.</remarks>
			public enum Direction { Left, Right }
			""";

		Assert.IsEmpty(NamesWithoutRoute(Parse(Source)));
	}

	[TestMethod]
	public void ASentenceOutsideTheRemarksIsNoRoute()
	{
		const string Source = """
			/// <summary>Members added after 1.0 arrive as default interface members.</summary>
			public interface IFirst { }

			/// <summary>Provides items.</summary>
			/// <remarks>A provider reads the items on a pool thread.</remarks>
			public interface ISecond { }

			/// <summary>The enum can grow.</summary>
			public enum Kind { A }

			/// <summary>Names a kind.</summary>
			/// <remarks>A host that draws by kind keeps a default drawing for the rest.</remarks>
			public enum Other { A }

			public enum Undocumented { A }
			""";

		Assert.AreEqual("IFirst, ISecond, Kind, Other, Undocumented", string.Join(", ", NamesWithoutRoute(Parse(Source))));
	}

	[TestMethod]
	public void AMentionInPassingIsNoRoute()
	{
		const string Source = """
			/// <summary>Provides items.</summary>
			/// <remarks>The coordinator reads the sibling interface IExtra. A default interface member answers the fallback.</remarks>
			public interface IProvider { }

			/// <summary>Names a state.</summary>
			/// <remarks>The popup is closed when the request ends, and a host can add items.</remarks>
			public enum State { A }
			""";

		Assert.AreEqual("IProvider, State", string.Join(", ", NamesWithoutRoute(Parse(Source))));
	}

	[TestMethod]
	public void AnInterfaceNeedsAnInterfaceWordingAndAnEnumAnEnumWording()
	{
		const string Source = """
			/// <summary>Provides items.</summary>
			/// <remarks>The enum can grow as the library learns another kind.</remarks>
			public interface IProvider { }

			/// <summary>Names a kind.</summary>
			/// <remarks>Members added after 1.0 arrive as default interface members.</remarks>
			public enum Kind { A }
			""";

		Assert.AreEqual("IProvider, Kind", string.Join(", ", NamesWithoutRoute(Parse(Source))));
	}

	[TestMethod]
	public void AGenericTwinOfAnInterfaceIsReadToo()
	{
		const string Source = """
			/// <summary>Provides items.</summary>
			/// <remarks>Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.</remarks>
			public interface IItems { }

			/// <summary>Provides typed items.</summary>
			public interface IItems<T> : IItems { }
			""";

		Assert.AreEqual("IItems<T>", string.Join(", ", NamesWithoutRoute(Parse(Source))));
	}

	[TestMethod]
	public void ACopyOfASharedFileIsReadOnce()
	{
		const string Source = """
			/// <summary>Names a kind.</summary>
			public enum Kind { A }
			""";

		HashSet<string> seen = new(StringComparer.Ordinal);
		SyntaxNode root = Parse(Source);

		Assert.AreEqual(1, TypesWithoutRoute<EnumDeclarationSyntax>(path: "shared.cs", root, phrases: s_enumPhrases, seen).Count());
		Assert.AreEqual(0, TypesWithoutRoute<EnumDeclarationSyntax>(path: "shared.cs", root, phrases: s_enumPhrases, seen).Count());
	}

	[TestMethod]
	public void OnlyATypeThatAHostCanNameNeedsARoute()
	{
		const string Source = """
			internal interface IHidden { }

			internal enum HiddenKind { A }

			public sealed class Holder
			{
				private enum Inner { A }

				public enum Open { A }
			}

			internal sealed class Wrapper
			{
				public enum Reachable { A }
			}
			""";

		Assert.AreEqual("Holder.Open", string.Join(", ", NamesWithoutRoute(Parse(Source))));
	}

	private static List<string> ViolationsOf<TDeclaration>(string[] phrases, string noun, string remedy)
		where TDeclaration : BaseTypeDeclarationSyntax
	{
		List<string> violations = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (ProductFile file in ProductSyntax.Files())
		{
			foreach ((string key, _) in TypesWithoutRoute<TDeclaration>(path: file.Path, root: file.Root, phrases, seen))
			{
				if (!s_withoutRoute.Allows(key))
					violations.Add(s_withoutRoute.Rejection($"{key} is a public {noun} whose remarks state no growth route. {remedy}", Guard));
			}
		}

		Assert.IsGreaterThan(0, seen.Count, $"The guard read no public {noun}, so it checks nothing.");

		violations.AddRange(s_withoutRoute.UnmatchedMessages(Guard));
		violations.Sort(StringComparer.Ordinal);

		return violations;
	}

	/// <summary>
	/// Lists the public types of one kind in a source whose remarks state no route, each with its key and its name.
	/// </summary>
	/// <remarks>
	/// A type whose key is already in <paramref name="seen"/> was read from an earlier copy of a shared file, which
	/// every project that compiles it yields once, and is skipped. The key and the name carry the type parameters, so a
	/// generic twin of an interface in the same file is a type of its own.
	/// </remarks>
	private static IEnumerable<(string Key, string Name)> TypesWithoutRoute<TDeclaration>(
		string path,
		SyntaxNode root,
		string[] phrases,
		HashSet<string> seen
	)
		where TDeclaration : BaseTypeDeclarationSyntax
	{
		foreach (TDeclaration type in root.DescendantNodes().OfType<TDeclaration>().Where(type => ProductSyntax.IsReachable(type)))
		{
			string name = ProductSyntax.NameOf(type) + (type as TypeDeclarationSyntax)?.TypeParameterList;
			string key = $"{path}: {name}";

			if (seen.Add(key) && !StatesRoute(type, phrases))
				yield return (key, name);
		}
	}

	// The names of the interfaces and then the enums of a source that state no route.
	private static string[] NamesWithoutRoute(SyntaxNode root)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);

		return
		[
			.. TypesWithoutRoute<InterfaceDeclarationSyntax>(path: "source.cs", root, phrases: s_interfacePhrases, seen).Select(type => type.Name),
			.. TypesWithoutRoute<EnumDeclarationSyntax>(path: "source.cs", root, phrases: s_enumPhrases, seen).Select(type => type.Name),
		];
	}

	private static bool StatesRoute(BaseTypeDeclarationSyntax type, string[] phrases)
	{
		string remarks = RemarksOf(type);
		return phrases.Any(phrase => remarks.Contains(phrase, StringComparison.OrdinalIgnoreCase));
	}

	// The prose of the remarks element of the doc comment above a type, on one line: a phrase that wraps across lines is
	// still one phrase, and the summary and the members of the type are not read.
	private static string RemarksOf(BaseTypeDeclarationSyntax type)
	{
		DocumentationCommentTriviaSyntax? comment = type
			.GetLeadingTrivia()
			.Select(trivia => trivia.GetStructure())
			.OfType<DocumentationCommentTriviaSyntax>()
			.LastOrDefault();

		XmlElementSyntax? remarks = comment
			?.Content.OfType<XmlElementSyntax>()
			.FirstOrDefault(element => element.StartTag.Name.ToString() == "remarks");

		if (remarks is null)
			return string.Empty;

		string text = string.Join(
			" ",
			remarks.DescendantTokens().Where(token => token.IsKind(SyntaxKind.XmlTextLiteralToken)).Select(token => token.Text)
		);

		return Whitespace().Replace(text, " ");
	}

	private static SyntaxNode Parse(string source) =>
		CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse)).GetRoot();

	[GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
	private static partial Regex Whitespace();
}
