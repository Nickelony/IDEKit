using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A record that replaces the synthesized equality declares <c>GetHashCode</c> beside <c>Equals</c> and names
/// every member in both, so a member added later cannot drop out of the comparison unnoticed.
/// </summary>
/// <remarks>
/// A record that names its role as a capability snapshot, which a host compares to detect a change,
/// compares its collections by content.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class RecordEqualityGuardTests
{
	private const string Guard = nameof(RecordEqualityGuardTests);

	// A type name whose generic or array form holds more than one value.
	private static readonly HashSet<string> s_collectionNames = new(StringComparer.Ordinal)
	{
		"Dictionary",
		"FrozenDictionary",
		"FrozenSet",
		"HashSet",
		"ICollection",
		"IDictionary",
		"IEnumerable",
		"IList",
		"ImmutableArray",
		"ImmutableDictionary",
		"ImmutableHashSet",
		"ImmutableList",
		"IReadOnlyCollection",
		"IReadOnlyDictionary",
		"IReadOnlyList",
		"IReadOnlySet",
		"ISet",
		"List",
		"ReadOnlyCollection",
	};

	// A record that declares Equals and leaves a state member out of Equals or GetHashCode, keyed "{path}: {type}.{member}".
	private static readonly AllowList s_unnamedMembers = new(
		"record members that the equality leaves out",

		(
			"src/CodeKit/Editor/Nickelony.CodeKit.Editor/Navigation/NavigationLocation.cs: NavigationLocation.*",
			"Equals forwards to IsEquivalentTo, which compares every member under the caller's string comparison."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands/CommandRunRequest.cs: CommandRunRequest.Arguments",
			"Equality compares the printed text of the arguments, which the record keeps beside the parsed element."
		),

		(
			"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Completion/CompletionRequest.cs: CompletionRequest.Snapshot",
			"Equality compares the text, which a request over a snapshot and a request over its text share."
		),

		(
			"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Editing/WorkspaceEdit.cs: WorkspaceEdit.HasResourceOperations",
			"The flag is derived from Changes, which the equality compares."
		)
	);

	// A record named for a capability snapshot that holds a collection and declares no Equals, keyed "{path}: {type}".
	private static readonly AllowList s_referenceSnapshots = new("capability records that compare a collection by reference");

	[TestMethod]
	public void ARecordThatDeclaresEqualsDeclaresGetHashCode()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach ((string key, RecordDeclarationSyntax record) in Records())
		{
			if (DeclaredEquals(record) is null)
				continue;

			read++;

			if (DeclaredGetHashCode(record) is null)
				offenders.Add(key);
		}

		Assert.IsGreaterThan(0, read, "The guard found no record that declares Equals, so it checks nothing.");

		List<string> violations =
		[
			.. offenders
				.Order(StringComparer.Ordinal)
				.Select(offender => $"{offender} declares Equals(T?) and no GetHashCode, so two equal values would hash apart. [{Guard}]"),
		];

		Assert.IsEmpty(violations, "Record equality:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ARecordThatDeclaresEqualsNamesEveryStateMemberInEqualsAndInGetHashCode()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);

		foreach ((string key, RecordDeclarationSyntax record) in Records())
		{
			MethodDeclarationSyntax? equals = DeclaredEquals(record);

			if (equals is null)
				continue;

			HashSet<string> inEquals = IdentifiersOf(equals);
			HashSet<string> inHashCode = DeclaredGetHashCode(record) is { } hashCode ? IdentifiersOf(hashCode) : [];

			foreach (string member in StateMembers(record))
			{
				string field = "_" + char.ToLowerInvariant(member[0]) + member[1..];

				if (inEquals.Contains(member) || inEquals.Contains(field))
				{
					if (inHashCode.Contains(member) || inHashCode.Contains(field))
						continue;

					offenders.Add($"{key}.{member} (GetHashCode)");
				}
				else
				{
					offenders.Add($"{key}.{member} (Equals)");
				}
			}
		}

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal))
		{
			string entry = offender[..offender.IndexOf(" (", StringComparison.Ordinal)];

			if (!s_unnamedMembers.Allows(entry))
			{
				string consequence = offender.EndsWith("(Equals)", StringComparison.Ordinal)
					? "so two values that differ in it compare equal."
					: "so values that differ only in it share a hash code.";

				violations.Add(s_unnamedMembers.Rejection($"{offender} leaves a state member out of the comparison, {consequence}", Guard));
			}
		}

		violations.AddRange(s_unnamedMembers.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Record members:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ACapabilitiesRecordThatHoldsACollectionComparesItByContent()
	{
		List<string> violations = [];
		int read = 0;

		foreach ((string key, RecordDeclarationSyntax record) in Records())
		{
			if (!record.Identifier.ValueText.EndsWith("Capabilities", StringComparison.Ordinal))
				continue;

			if (!record.Modifiers.Any(SyntaxKind.PublicKeyword) || !HoldsCollection(record))
				continue;

			read++;

			if (DeclaredEquals(record) is null && !s_referenceSnapshots.Allows(key))
			{
				violations.Add(
					s_referenceSnapshots.Rejection(
						$"{key} holds a collection and declares no Equals, so two snapshots with the same content compare unequal.",
						Guard
					)
				);
			}
		}

		Assert.IsGreaterThan(0, read, "The guard found no capabilities record that holds a collection, so it checks nothing.");

		violations.AddRange(s_referenceSnapshots.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Capability snapshots:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>Every record of the library projects, once for each file that declares it.</summary>
	private static IEnumerable<(string Key, RecordDeclarationSyntax Record)> Records()
	{
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach ((ProductFile file, TypeDeclarationSyntax type) in ProductSyntax.Types())
		{
			if (type is not RecordDeclarationSyntax record)
				continue;

			string key = $"{file.Path}: {ProductSyntax.NameOf(record)}";

			if (seen.Add(key))
				yield return (key, record);
		}
	}

	/// <summary>
	/// The declared <c>Equals</c> whose one parameter is the record itself, or <see langword="null"/> when the compiler
	/// synthesizes it.
	/// </summary>
	private static MethodDeclarationSyntax? DeclaredEquals(RecordDeclarationSyntax record)
	{
		return record
			.Members.OfType<MethodDeclarationSyntax>()
			.FirstOrDefault(method =>
				method.Identifier.ValueText == "Equals"
				&& method.ParameterList.Parameters.Count == 1
				&& method.ParameterList.Parameters[0].Type is { } type
				&& NameOfType(type) == record.Identifier.ValueText
			);
	}

	private static MethodDeclarationSyntax? DeclaredGetHashCode(RecordDeclarationSyntax record)
	{
		return record
			.Members.OfType<MethodDeclarationSyntax>()
			.FirstOrDefault(method => method.Identifier.ValueText == "GetHashCode" && method.ParameterList.Parameters.Count == 0);
	}

	private static string NameOfType(TypeSyntax type)
	{
		return type switch
		{
			NullableTypeSyntax nullable => NameOfType(nullable.ElementType),
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			GenericNameSyntax generic => generic.Identifier.ValueText,
			_ => string.Empty,
		};
	}

	/// <summary>
	/// The members that carry the value of the record: its positional parameters and each instance
	/// property that stores one, which has an <c>init</c> or <c>set</c> accessor or is an automatic property.
	/// A property that computes its value from other members is not state.
	/// </summary>
	private static IEnumerable<string> StateMembers(RecordDeclarationSyntax record)
	{
		if (record.ParameterList is { } parameters)
		{
			foreach (ParameterSyntax parameter in parameters.Parameters)
				yield return parameter.Identifier.ValueText;
		}

		foreach (PropertyDeclarationSyntax property in record.Members.OfType<PropertyDeclarationSyntax>())
		{
			if (property.Modifiers.Any(SyntaxKind.StaticKeyword) || property.Modifiers.Any(SyntaxKind.PrivateKeyword))
				continue;

			if (property.ExpressionBody is not null || property.ExplicitInterfaceSpecifier is not null)
				continue;

			bool storesValue =
				property.AccessorList?.Accessors.Any(accessor =>
					accessor.IsKind(SyntaxKind.InitAccessorDeclaration)
					|| accessor.IsKind(SyntaxKind.SetAccessorDeclaration)
					|| (accessor.IsKind(SyntaxKind.GetAccessorDeclaration) && accessor.Body is null && accessor.ExpressionBody is null)
				) == true;

			if (storesValue)
				yield return property.Identifier.ValueText;
		}
	}

	private static bool HoldsCollection(RecordDeclarationSyntax record)
	{
		IEnumerable<TypeSyntax> types = record
			.Members.OfType<PropertyDeclarationSyntax>()
			.Where(property => !property.Modifiers.Any(SyntaxKind.StaticKeyword))
			.Select(property => property.Type);

		if (record.ParameterList is { } parameters)
			types = types.Concat(parameters.Parameters.Select(parameter => parameter.Type).OfType<TypeSyntax>());

		return types.Any(IsCollection);
	}

	private static bool IsCollection(TypeSyntax type)
	{
		return type switch
		{
			NullableTypeSyntax nullable => IsCollection(nullable.ElementType),
			ArrayTypeSyntax => true,
			GenericNameSyntax generic => s_collectionNames.Contains(generic.Identifier.ValueText),
			_ => false,
		};
	}

	private static HashSet<string> IdentifiersOf(MethodDeclarationSyntax method)
	{
		return method
			.DescendantNodes()
			.OfType<IdentifierNameSyntax>()
			.Select(identifier => identifier.Identifier.ValueText)
			.ToHashSet(StringComparer.Ordinal);
	}
}
