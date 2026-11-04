using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The null-forgiving operator marks an invariant that is proven but out of the compiler's reach, so each use in product code is listed with the
/// invariant it relies on, and a new use reaches a reviewer as a decision.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class NullForgivingGuardTests
{
	private const string Guard = nameof(NullForgivingGuardTests);

	private const int MaxOperandCharacters = 48;

	// A use of the operator in a library, keyed "{path}: {type}.{member}: {operand}!" with the operand cut at 48 characters.
	private static readonly AllowList s_uses = new(
		"null-forgiving uses",

		(
			"shared/Editor.LanguageFeatures/Presentation/FeaturePopupPresenter.cs: FeaturePopupPresenter.Show: _textArea.Document!",
			"CanShow, checked first, returns false when the text area holds no document."
		),

		(
			"shared/Editor/Editing/TextEditorEditTarget.cs: TextEditorEditTarget.ReplaceBatch: applicable.First!",
			"A batch without an offset map holds exactly one operation that changes text, and that operation is First."
		),

		(
			"shared/Editor/Text/DocumentLineStateCache.cs: DocumentLineStateCache.GetLineStartState: default!",
			"TState is unconstrained, and a disposed cache or a line at or below 1 reports the documented default state."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Documents/Replacement/DocumentReplacementApplier.cs: DocumentReplacementApplier.ApplyCoreAsync: attempt.Failure!",
			"An attempt that holds no store result holds the failure that explains it."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Documents/Store/DirectoryOperationRunner.cs: DirectoryOperationRunner.DeleteAsync: exception!",
			"The catch-all arm handles AbortReason.Faulted, which the faulting path raises together with its exception."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Documents/Store/DirectoryOperationRunner.cs: DirectoryOperationRunner.RenameAsync: exception!",
			"The catch-all arm handles AbortReason.Faulted, which the faulting path raises together with its exception."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Editor/Highlighting/IncrementalLineStateCache.cs: IncrementalLineStateCache.EnsureFirstLineStateCached: default!",
			"The state of the first line is the documented default(TState), which a reference state type may leave null."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Editor/Highlighting/IncrementalLineStateCache.cs: IncrementalLineStateCache.GetLineStartState: default!",
			"The state of a line at or below 1 is the documented default(TState), which a reference state type may leave null."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Editor/Themes/ThemeCatalog.cs: ThemeCatalog.TryGetTheme: resolved!",
			"The constructor skips null themes, so a lookup that succeeds resolves a non-null theme."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.LanguageFeatures.Controllers/DocumentSymbols/SymbolQueryMatcher.cs: SymbolQueryMatcher.MatchesContainerWords: _whole!",
			"The container matcher exists only for a non-empty query, which also has the whole-query matcher."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.LanguageFeatures.Controllers/DocumentSymbols/SymbolQueryMatcher.cs: SymbolQueryMatcher.TryMatch: _name!",
			"The name matcher is set together with the whole-query matcher, and the method returned earlier when that one is null."
		),

		(
			"src/CodeKit/Nickelony.CodeKit.Markdown/Model/MarkdownDocumentModelBuilder.cs: MarkdownDocumentModelBuilder.CreateImagePlaceholderText: image.Url!",
			"The other arm of the conditional rejects a null or blank Url."
		),

		(
			"src/Lsp/Nickelony.Lsp.Client/ServerMessages/SequentialSubscription.cs: SequentialSubscription.ScheduleDrain: state!",
			"QueueUserWorkItem passes the subscription itself as the state."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Json/TolerantCollectionJsonConverter.cs: TolerantCollectionJsonConverter.CreateConverter: Activator.CreateInstance(...)!",
			"The closed converter type declares a constructor for these arguments, so the call creates an instance."
		),

		(
			"src/Lsp/Nickelony.Lsp.Protocol/Json/TolerantCollectionJsonConverter.cs: TolerantCollectionJsonConverter.TolerantCollectionConverter.Write: value!",
			"The serializer never invokes a converter for a null reference value."
		),

		(
			"src/Lsp/Nickelony.Lsp.Provider/Pipeline/RequestRunner.cs: RequestRunner.SendAsync: response!",
			"A succeeded outcome carries the response of the server."
		),

		(
			"src/Lsp/Nickelony.Lsp.Provider/Watching/Changes/WorkspaceChangeForwarder.cs: WorkspaceChangeForwarder.Dispose: owner!",
			"ContinueWith passes the forwarder itself as the state."
		),

		(
			"src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination/Requests/LatestRequestGate.cs: LatestRequestGate.RunCoreAsync: onFailure!",
			"The filter of the catch, ShouldReportFailure, returns false for a null handler."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/CommandMcpPipe.cs: CommandMcpPipe.CreateWindowsServer: identity.Owner!",
			"The identity of the current process always has an owner security identifier."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/CommandMcpSession.cs: CommandMcpSession.CreateOptions: context.Params!",
			"The Model Context Protocol requires the parameters of a tool call."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/CommandMcpToolSet.cs: CommandMcpToolSet.ListCommands: problem!",
			"A Try call that returned false has set its problem."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/CommandMcpToolSet.cs: CommandMcpToolSet.TryGetId: invalid!",
			"A Try call that returned false has set its problem."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands/CommandRunState.cs: CommandRunState.Complete: _handler!",
			"Complete runs after the handler task was stored and finished, so reading its result does not block."
		),

		(
			"src/Toolkit/Commands/Nickelony.Toolkit.Commands/CommandRunState.cs: CommandRunState.FinishAsync: _result!",
			"PublishOnce stores the result before FinishAsync returns it."
		),

		(
			"src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Bindings/KeyBindingMapBuilder.cs: KeyBindingMapBuilder.Build: entry!",
			"The override is in use only when the entry is not null."
		),

		(
			"src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/Keys/KeyStroke.cs: KeyStroke.CreateKeyNames: Enum.GetName(...)!",
			"Every value that Enum.GetValues returns is a defined member, so it has a name."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs: FuzzyMatcher.IsWholePath: description!",
			"A folder length above one means that the description is non-empty."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs: FuzzyMatcher.ScoreCandidate: descriptionOfPiece!",
			"The list of a piece exists exactly when the union list does, and the union list is non-null here."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs: FuzzyMatcher.ScoreCandidate: labelOfPiece!",
			"The list of a piece exists exactly when the union list does, and the union list is non-null here."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs: FuzzyMatcher.ScoreDescriptionAndLabel: labelPositions!",
			"The positions list exists only when the label positions list does."
		),

		(
			"src/Toolkit/Nickelony.Toolkit.FuzzyMatching/FuzzyMatcher.cs: FuzzyMatcher.ScorePiece: description!",
			"hasDescription holds here, so the description is neither null nor empty."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Commands/CommandQuickPickProvider.cs: CommandQuickPickProvider.CreateItem: FirstText(...)!",
			"The inner fallback is the id of the descriptor, which is set, so the result is never null."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Modes/QuickPickModeResolver.cs: QuickPickModeResolver.Default: Help!",
			"The constructor rejects a resolver with neither a default provider nor the help mode."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Ranking/QuickPickRanker.cs: QuickPickRanker.GroupByOrder: run!",
			"TryGetValue assigns the run when it returns true, and the branch for false creates the run before it is read."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Threading/QuickPickDispatcher.cs: QuickPickDispatcher.Invoke: default!",
			"The callback assigns the result unless it throws, and the captured failure is rethrown before the result is returned."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Threading/QuickPickDispatcher.cs: QuickPickDispatcher.ScheduledCallback..ctor: state!",
			"The context passes back the state object that was posted with the callback, which is of the cast type."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Threading/QuickPickDispatcher.cs: QuickPickDispatcher.ScheduledCallback.Post: state!",
			"The context passes back the state object that was posted with the callback, which is of the cast type."
		),

		(
			"src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/Threading/QuickPickDispatcher.cs: QuickPickDispatcher.TryPost: state!",
			"The context passes back the state object that was posted with the callback, which is of the cast type."
		)
	);

	[TestMethod]
	public void EveryNullForgivingOperatorOfAProductMemberIsListedWithItsInvariant()
	{
		HashSet<string> keys = new(StringComparer.Ordinal);
		int files = 0;

		foreach (ProductFile file in ProductSyntax.Files())
		{
			files++;

			foreach (
				PostfixUnaryExpressionSyntax site in file
					.Root.DescendantNodes()
					.OfType<PostfixUnaryExpressionSyntax>()
					.Where(node => node.IsKind(SyntaxKind.SuppressNullableWarningExpression))
			)
			{
				keys.Add(KeyOf(file.Path, site));
			}
		}

		Assert.IsGreaterThan(0, files, "No library project compiles a source file, so the guard checks nothing.");

		List<string> violations = [];

		foreach (string key in keys.Order(StringComparer.Ordinal))
		{
			if (!s_uses.Allows(key))
			{
				violations.Add(
					s_uses.Rejection(
						$"{key} forgives a null, and the invariant is not listed. Use flow analysis, an explicit check or a nullability attribute, or list the invariant.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_uses.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Null-forgiving operators:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	private static string KeyOf(string path, PostfixUnaryExpressionSyntax site)
	{
		// A call is named by its callee, so the key does not change with the arguments.
		string operand = site.Operand is InvocationExpressionSyntax call
			? call.Expression + "(...)"
			: string.Join(' ', site.Operand.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

		if (operand.Length > MaxOperandCharacters)
			operand = operand[..MaxOperandCharacters] + "...";

		MemberDeclarationSyntax? member = site.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(candidate => candidate is not BaseTypeDeclarationSyntax);
		BaseTypeDeclarationSyntax? type = site.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();

		return $"{path}: {(type is null ? "?" : ProductSyntax.NameOf(type))}.{MemberName(member)}: {operand}!";
	}

	private static string MemberName(MemberDeclarationSyntax? member)
	{
		return member switch
		{
			MethodDeclarationSyntax method => method.Identifier.ValueText,
			ConstructorDeclarationSyntax => ".ctor",
			PropertyDeclarationSyntax property => property.Identifier.ValueText,
			IndexerDeclarationSyntax => "this[]",
			FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.ValueText,
			OperatorDeclarationSyntax @operator => "operator " + @operator.OperatorToken.ValueText,
			ConversionOperatorDeclarationSyntax => "conversion",
			_ => member?.Kind().ToString() ?? "?",
		};
	}
}
