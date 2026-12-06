using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A public or protected value is never a <c>const</c> outside the name classes, because the compiler
/// copies a constant into every caller, so a later change of its value never reaches a host that was compiled
/// against the older one. A value that a library may change is a static read-only property.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class PublicConstantGuardTests
{
	private const string Guard = nameof(PublicConstantGuardTests);

	// A public or protected constant of a reachable type, keyed "{path}: {type}.{member}", where a prefix entry covers every constant of a type.
	private static readonly AllowList s_constants = new(
		"public constants",

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Failures/DocumentOperationFailureCodes.cs: DocumentOperationFailureCodes.*",
			"A failure code is a name that hosts match and that the library never changes; the set is open."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents/Replacement/DocumentReplacementFailureCodes.cs: DocumentReplacementFailureCodes.*",
			"A failure code is a name that hosts match and that the library never changes; the set is open."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/DocumentViewOperationFailureCodes.cs: DocumentViewOperationFailureCodes.*",
			"A failure code is a name that hosts match and that the library never changes; the set is open."
		),

		(
			"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/SemanticTokens/SemanticTokenModifiers.cs: SemanticTokenModifiers.*",
			"The protocol fixes the name of each semantic token modifier."
		),

		(
			"src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/SemanticTokens/SemanticTokenTypes.cs: SemanticTokenTypes.*",
			"The protocol fixes the name of each semantic token type."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Diagnostics/DocumentDiagnosticReportPayload.cs: DocumentDiagnosticReportPayload.FullKind",
			"The protocol fixes the value of the report kind on the wire."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Diagnostics/DocumentDiagnosticReportPayload.cs: DocumentDiagnosticReportPayload.UnchangedKind",
			"The protocol fixes the value of the report kind on the wire."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Editing/WorkspaceDocumentChangePayload.cs: WorkspaceDocumentChangePayload.CreateKind",
			"The protocol fixes the value of the resource-operation kind on the wire."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Editing/WorkspaceDocumentChangePayload.cs: WorkspaceDocumentChangePayload.DeleteKind",
			"The protocol fixes the value of the resource-operation kind on the wire."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Editing/WorkspaceDocumentChangePayload.cs: WorkspaceDocumentChangePayload.RenameKind",
			"The protocol fixes the value of the resource-operation kind on the wire."
		),

		("src/Lsp/Nickelony.Lsp.Protocol/LspErrorCodes.cs: LspErrorCodes.*", "The JSON-RPC and LSP specifications fix the value of each error code."),

		("src/Lsp/Nickelony.Lsp.Protocol/LspMethodNames.cs: LspMethodNames.*", "The protocol fixes the name of each method."),

		(
			"src/Lsp/Nickelony.Lsp.Provider.Abstractions/Failures/ProviderFailureCodes.cs: ProviderFailureCodes.*",
			"A failure code is a name that hosts match and that the library never changes; the set is open."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FileWatching/Supervision/FileWatchFailureCodes.cs: FileWatchFailureCodes.*",
			"A failure code is a name that hosts match and that the library never changes; the set is open."
		)
	);

	[TestMethod]
	public void APublicConstantIsANameThatAProtocolOrAContractFixes()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach ((ProductFile file, TypeDeclarationSyntax type) in ProductSyntax.Types())
		{
			if (!ProductSyntax.IsReachable(type))
				continue;

			read++;

			foreach (
				FieldDeclarationSyntax field in type
					.Members.OfType<FieldDeclarationSyntax>()
					.Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword) && ProductSyntax.IsVisible(field, type))
			)
			{
				offenders.UnionWith(
					field.Declaration.Variables.Select(variable => $"{file.Path}: {ProductSyntax.NameOf(type)}.{variable.Identifier.ValueText}")
				);
			}
		}

		Assert.IsGreaterThan(0, read, "The guard read no public type, so it checks nothing.");

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal).Where(offender => !s_constants.Allows(offender)))
		{
			violations.Add(
				s_constants.Rejection(
					$"{offender} is a public constant. Make it a static read-only property, because the compiler copies a constant into every caller and a later value never reaches a compiled host.",
					Guard
				)
			);
		}

		violations.AddRange(s_constants.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Public constants:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}
}
