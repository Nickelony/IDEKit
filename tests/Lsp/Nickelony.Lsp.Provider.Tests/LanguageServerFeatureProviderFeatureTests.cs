using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the aggregate's feature members: each reaches its feature provider, and each guards a missing request.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderFeatureTests
{
	private const string Content = "local a = 1";

	private static readonly string s_workspaceRoot = Path.Combine(Path.GetTempPath(), "ls-provider-features-" + Guid.NewGuid().ToString("N"));
	private static readonly string s_filePath = Path.Combine(s_workspaceRoot, "Scripts", "test.test");

	private static FakeLanguageServerClient CreateClient()
	{
		return new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsHover = true,
			SupportsDefinition = true,
			SupportsTypeDefinition = true,
			SupportsDeclaration = true,
			SupportsImplementation = true,
			SupportsSignatureHelp = true,
			SupportsReferences = true,
			SupportsDocumentHighlights = true,
			SupportsSelectionRanges = true,
			SupportsDocumentLinks = true,
			SupportsInlayHints = true,
			SupportsInlineCompletions = true,
			SupportsCodeLenses = true,
			SupportsDocumentColors = true,
			SupportsLinkedEditing = true,
			SupportsInlineValues = true,
			SupportsCallHierarchy = true,
			SupportsTypeHierarchy = true,
			SupportsRename = true,
			SupportsFormatting = true,
			SupportsRangeFormatting = true,
			SupportsOnTypeFormatting = true,
			SupportsDocumentSymbols = true,
			SupportsCodeActions = true,
		};
	}

	private static async Task AssertReachesTheServerAsync(Func<LanguageServerFeatureProvider, Task> call, string method)
	{
		using FakeLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		await call(provider).ConfigureAwait(false);

		Assert.Contains(method, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetCompletionItemsAsync_SendsACompletionRequest()
	{
		var request = new CompletionRequest(TestDocumentUris.Of(s_filePath), Content, caretOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetCompletionItemsAsync(request), LspMethodNames.Completion);
	}

	[TestMethod]
	public async Task GetHoverAsync_SendsAHoverRequest()
	{
		var request = new HoverRequest(TestDocumentUris.Of(s_filePath), Content, hoveredOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetHoverAsync(request), LspMethodNames.Hover);
	}

	[TestMethod]
	public async Task GetDefinitionAsync_SendsADefinitionRequest()
	{
		var request = new DefinitionRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolName: "a", symbolOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetDefinitionAsync(request), LspMethodNames.Definition);
	}

	[TestMethod]
	public async Task GetTypeDefinitionAsync_SendsATypeDefinitionRequest()
	{
		var request = new DefinitionRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolName: "a", symbolOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetTypeDefinitionAsync(request), LspMethodNames.TypeDefinition);
	}

	[TestMethod]
	public async Task GetDeclarationAsync_SendsADeclarationRequest()
	{
		var request = new DefinitionRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolName: "a", symbolOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetDeclarationAsync(request), LspMethodNames.Declaration);
	}

	[TestMethod]
	public async Task GetImplementationsAsync_SendsAnImplementationRequest()
	{
		var request = new DefinitionRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolName: "a", symbolOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetImplementationsAsync(request), LspMethodNames.Implementation);
	}

	[TestMethod]
	public async Task TheDefinitionRelatives_AgainstAServerThatAdvertisesNone_SendNothing()
	{
		using var client = new FakeLanguageServerClient { IsReady = false, SupportsDefinition = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var request = new DefinitionRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolName: "a", symbolOffset: 0);

		Assert.IsNull(await provider.GetTypeDefinitionAsync(request));
		Assert.IsNull(await provider.GetDeclarationAsync(request));
		Assert.IsEmpty(await provider.GetImplementationsAsync(request));

		Assert.DoesNotContain(LspMethodNames.TypeDefinition, client.GetSentMethodNames());
		Assert.DoesNotContain(LspMethodNames.Declaration, client.GetSentMethodNames());
		Assert.DoesNotContain(LspMethodNames.Implementation, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetDocumentHighlightsAsync_SendsADocumentHighlightRequest()
	{
		var request = new DocumentHighlightRequest(TestDocumentUris.Of(s_filePath), Content, caretOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetDocumentHighlightsAsync(request), LspMethodNames.DocumentHighlight);
	}

	[TestMethod]
	public async Task GetSelectionRangesAsync_SendsASelectionRangeRequest()
	{
		var request = new SelectionRangeRequest(TestDocumentUris.Of(s_filePath), Content, offset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetSelectionRangesAsync(request), LspMethodNames.SelectionRange);
	}

	[TestMethod]
	public async Task GetDocumentLinksAsync_SendsADocumentLinkRequest()
	{
		var request = new DocumentLinkRequest(TestDocumentUris.Of(s_filePath), Content);
		await AssertReachesTheServerAsync(provider => provider.GetDocumentLinksAsync(request), LspMethodNames.DocumentLink);
	}

	[TestMethod]
	public async Task GetInlayHintsAsync_SendsAnInlayHintRequest()
	{
		var request = new InlayHintRequest(TestDocumentUris.Of(s_filePath), Content, new TextRange(0, Content.Length));
		await AssertReachesTheServerAsync(provider => provider.GetInlayHintsAsync(request), LspMethodNames.InlayHint);
	}

	[TestMethod]
	public async Task GetInlineCompletionsAsync_SendsAnInlineCompletionRequest()
	{
		var request = new InlineCompletionRequest(
			documentUri: TestDocumentUris.Of(s_filePath),
			documentText: Content,
			caretOffset: 0,
			triggerKind: Nickelony.CodeKit.LanguageFeatures.InlineCompletions.InlineCompletionTriggerKind.Invoked
		);

		await AssertReachesTheServerAsync(provider => provider.GetInlineCompletionsAsync(request), LspMethodNames.InlineCompletion);
	}

	[TestMethod]
	public async Task ResolveAsync_AsksOnlyForAHintTheProviderListed()
	{
		using var client = new FakeLanguageServerClient { SupportsInlayHints = true, SupportsInlayHintResolve = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var foreign = new InlayHint(0, "x");
		InlayHint answered = await ((IInlayHintResolver)provider).ResolveAsync(foreign);

		Assert.AreSame(foreign, answered);
		Assert.DoesNotContain(LspMethodNames.InlayHintResolve, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetCodeLensesAsync_SendsACodeLensRequest()
	{
		var request = new CodeLensRequest(TestDocumentUris.Of(s_filePath), Content);
		await AssertReachesTheServerAsync(provider => provider.GetCodeLensesAsync(request), LspMethodNames.CodeLens);
	}

	[TestMethod]
	public async Task ResolveAsync_AsksOnlyForALensTheProviderListed()
	{
		using var client = new FakeLanguageServerClient { SupportsCodeLenses = true, SupportsCodeLensResolve = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var foreign = new CodeLens(new TextRange(0, 0));
		CodeLens answered = await ((ICodeLensResolver)provider).ResolveAsync(foreign);

		Assert.AreSame(foreign, answered);
		Assert.DoesNotContain(LspMethodNames.CodeLensResolve, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task PrepareCallHierarchyAsync_SendsAPrepareRequest()
	{
		var request = new HierarchyRequest(TestDocumentUris.Of(s_filePath), Content, 0);
		await AssertReachesTheServerAsync(provider => provider.PrepareCallHierarchyAsync(request), LspMethodNames.PrepareCallHierarchy);
	}

	[TestMethod]
	public async Task PrepareTypeHierarchyAsync_SendsAPrepareRequest()
	{
		var request = new HierarchyRequest(TestDocumentUris.Of(s_filePath), Content, 0);
		await AssertReachesTheServerAsync(provider => provider.PrepareTypeHierarchyAsync(request), LspMethodNames.PrepareTypeHierarchy);
	}

	[TestMethod]
	public async Task GetIncomingCallsAsync_AnItemTheProviderDidNotListGetsNoAnswerAndSendsNothing()
	{
		using var client = new FakeLanguageServerClient { SupportsCallHierarchy = true, SupportsTypeHierarchy = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var foreign = new HierarchyItem(
			name: "f",
			kind: DocumentSymbolKind.Function,
			documentUri: TestDocumentUris.Of(s_filePath),
			range: default,
			selectionRange: default
		);

		Assert.IsNull(await provider.GetIncomingCallsAsync(foreign));
		Assert.IsNull(await provider.GetOutgoingCallsAsync(foreign));
		Assert.IsNull(await provider.GetSupertypesAsync(foreign));
		Assert.IsNull(await provider.GetSubtypesAsync(foreign));
		Assert.AreEqual(0, client.SendRequestCount);
	}

	[TestMethod]
	public async Task GetDocumentColorsAsync_SendsADocumentColorRequest()
	{
		var request = new DocumentColorRequest(TestDocumentUris.Of(s_filePath), Content);
		await AssertReachesTheServerAsync(provider => provider.GetDocumentColorsAsync(request), LspMethodNames.DocumentColor);
	}

	[TestMethod]
	public async Task GetColorPresentationsAsync_SendsAColorPresentationRequest()
	{
		var request = new ColorPresentationRequest(
			documentUri: TestDocumentUris.Of(s_filePath),
			documentText: Content,
			range: new TextRange(offset: 10, length: 1),
			color: RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0))
		);

		await AssertReachesTheServerAsync(provider => provider.GetColorPresentationsAsync(request), LspMethodNames.ColorPresentation);
	}

	[TestMethod]
	public async Task GetLinkedEditingRangesAsync_SendsALinkedEditingRangeRequest()
	{
		var request = new LinkedEditingRangeRequest(TestDocumentUris.Of(s_filePath), Content, caretOffset: 6);
		await AssertReachesTheServerAsync(provider => provider.GetLinkedEditingRangesAsync(request), LspMethodNames.LinkedEditingRange);
	}

	[TestMethod]
	public async Task GetInlineValuesAsync_SendsAnInlineValueRequest()
	{
		var request = new InlineValueRequest(
			documentUri: TestDocumentUris.Of(s_filePath),
			documentText: Content,
			range: new TextRange(0, Content.Length),
			context: new InlineValueContext(FrameId: 1, StoppedLocation: new TextRange(0, 0))
		);

		await AssertReachesTheServerAsync(provider => provider.GetInlineValuesAsync(request), LspMethodNames.InlineValue);
	}

	[TestMethod]
	public void FeatureRefreshRequested_ForwardsTheRefreshOfTheClientToTheHostNamingTheFeature()
	{
		using var client = new FakeLanguageServerClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var kinds = new List<FeatureRefreshKinds>();

		((IFeatureRefreshSource)provider).FeatureRefreshRequested += (_, args) => kinds.Add(args.Kind);

		client.RaiseServerRefreshRequested(ServerRefreshKind.InlayHints);
		client.RaiseServerRefreshRequested(ServerRefreshKind.CodeLenses);
		client.RaiseServerRefreshRequested(ServerRefreshKind.InlineValues);

		Assert.AreSequenceEqual([FeatureRefreshKinds.InlayHints, FeatureRefreshKinds.CodeLenses, FeatureRefreshKinds.InlineValues], kinds);
	}

	[TestMethod]
	public async Task ResolveAsync_AsksOnlyForALinkTheProviderListed()
	{
		using var client = new FakeLanguageServerClient { SupportsDocumentLinks = true, SupportsDocumentLinkResolve = true };
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		var foreign = new DocumentLink(new TextRange(0, 3));
		DocumentLink answered = await ((IDocumentLinkResolver)provider).ResolveAsync(foreign);

		Assert.AreSame(foreign, answered);
		Assert.DoesNotContain(LspMethodNames.DocumentLinkResolve, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetReferencesAsync_SendsAReferencesRequest()
	{
		var request = new ReferenceRequest(TestDocumentUris.Of(s_filePath), Content, symbolOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetReferencesAsync(request), LspMethodNames.References);
	}

	[TestMethod]
	public async Task GetRenameEditsAsync_SendsARenameRequest()
	{
		var request = new RenameRequest(documentUri: TestDocumentUris.Of(s_filePath), documentText: Content, symbolOffset: 0, newName: "b");
		await AssertReachesTheServerAsync(provider => provider.GetRenameEditsAsync(request), LspMethodNames.Rename);
	}

	[TestMethod]
	public async Task PrepareRenameAsync_SendsAPrepareRenameRequest()
	{
		using FakeLanguageServerClient client = CreateClient();
		client.SupportsPrepareRename = true;

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		await provider.PrepareRenameAsync(new RenamePreparationRequest(TestDocumentUris.Of(s_filePath), Content, symbolOffset: 6));

		Assert.Contains(LspMethodNames.PrepareRename, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task PrepareRenameAsync_ForAServerWithoutPrepareProvider_AnswersTheIdentifierWithoutAskingTheServer()
	{
		using FakeLanguageServerClient client = CreateClient();
		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		RenamePreparationResult result = await provider.PrepareRenameAsync(
			new RenamePreparationRequest(TestDocumentUris.Of(s_filePath), Content, symbolOffset: 6)
		);

		Assert.AreEqual(RenamePreparationOutcome.Renameable, result.Outcome);
		Assert.AreEqual("a", result.Preparation?.Placeholder);
		Assert.DoesNotContain(LspMethodNames.PrepareRename, client.GetSentMethodNames());
	}

	[TestMethod]
	public async Task GetRangeFormattingEditsAsync_SendsARangeFormattingRequest()
	{
		var request = new RangeFormattingRequest(
			documentUri: TestDocumentUris.Of(s_filePath),
			documentText: Content,
			range: new TextRange(0, 5),
			options: FormattingOptions.Default
		);

		await AssertReachesTheServerAsync(provider => provider.GetRangeFormattingEditsAsync(request), LspMethodNames.RangeFormatting);
	}

	[TestMethod]
	public async Task GetOnTypeFormattingEditsAsync_SendsAnOnTypeFormattingRequest()
	{
		var request = new OnTypeFormattingRequest(
			documentUri: TestDocumentUris.Of(s_filePath),
			documentText: Content,
			caretOffset: 5,
			triggerCharacter: "}",
			options: FormattingOptions.Default
		);

		await AssertReachesTheServerAsync(provider => provider.GetOnTypeFormattingEditsAsync(request), LspMethodNames.OnTypeFormatting);
	}

	[TestMethod]
	public async Task TheOnTypeTriggerCharacters_AreTheNegotiatedOnesWhileTheProviderIsAvailable()
	{
		using var client = new FakeLanguageServerClient
		{
			IsReady = false,
			SupportsOnTypeFormatting = true,
			OnTypeFormattingTriggerCharacters = ["}", "\n"],
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		Assert.IsEmpty(((IOnTypeFormattingTriggerCharacters)provider).TriggerCharacters);

		provider.OpenDocument(TestDocumentUris.Of(s_filePath), Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TimeSpan.FromSeconds(10)));

		Assert.AreSequenceEqual(["}", "\n"], [.. ((IOnTypeFormattingTriggerCharacters)provider).TriggerCharacters]);
	}

	[TestMethod]
	public async Task RequestSemanticTokensForRangeAsync_SendsTheRangeRequestOfTheOffsetsOfTheRange()
	{
		var requests = new List<SemanticTokensRangeParams>();

		using var client = new FakeLanguageServerClient
		{
			IsReady = false,
			ConnectionGeneration = 1,
			SupportsSemanticTokensRange = true,
			SemanticTokenTypes = ["keyword"],

			SendRequestHandler = (_, parameters, _) =>
			{
				if (parameters is SemanticTokensRangeParams range)
				{
					lock (requests)
						requests.Add(range);
				}

				return Task.FromResult<object?>(null);
			},
		};

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		DocumentUri document = TestDocumentUris.Of(s_filePath);

		provider.OpenDocument(document, Content);
		Assert.IsTrue(await client.WaitForMethodCountAsync("textDocument/didOpen", 1, TimeSpan.FromSeconds(10)));

		await ((ISemanticTokensRangeTarget)provider).RequestSemanticTokensForRangeAsync(document, new TextRange(2, 3), CancellationToken.None);

		SemanticTokensRangeParams sent = Assert.ContainsSingle(requests);

		Assert.AreEqual(new PositionPayload(0, 2), sent.Range.Start);
		Assert.AreEqual(new PositionPayload(0, 5), sent.Range.End);
	}

	[TestMethod]
	public async Task GetFormattingEditsAsync_SendsAFormattingRequest()
	{
		var request = new FormattingRequest(TestDocumentUris.Of(s_filePath), Content, new FormattingOptions { TabSize = 4, InsertSpaces = true });
		await AssertReachesTheServerAsync(provider => provider.GetFormattingEditsAsync(request), LspMethodNames.Formatting);
	}

	[TestMethod]
	public async Task GetSignatureHelpAsync_SendsASignatureHelpRequest()
	{
		var request = new SignatureHelpRequest(TestDocumentUris.Of(s_filePath), Content, caretOffset: 0);
		await AssertReachesTheServerAsync(provider => provider.GetSignatureHelpAsync(request), LspMethodNames.SignatureHelp);
	}

	[TestMethod]
	public async Task GetDocumentSymbolsAsync_SendsADocumentSymbolRequest()
	{
		var request = new DocumentSymbolRequest(TestDocumentUris.Of(s_filePath), Content, filterText: string.Empty);
		await AssertReachesTheServerAsync(provider => provider.GetDocumentSymbolsAsync(request), LspMethodNames.DocumentSymbol);
	}

	[TestMethod]
	public async Task GetCodeActionsAsync_SendsACodeActionRequest()
	{
		var request = new CodeActionRequest(TestDocumentUris.Of(s_filePath), Content, new TextRange(0, 1));
		await AssertReachesTheServerAsync(provider => provider.GetCodeActionsAsync(request), LspMethodNames.CodeAction);
	}

	[TestMethod]
	public void EachFeatureMember_WithANullRequest_ThrowsAtTheCallBeforeAnyTraffic()
	{
		using FakeLanguageServerClient client = CreateClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetCompletionItemsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetHoverAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDefinitionAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetTypeDefinitionAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDeclarationAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetImplementationsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetReferencesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDocumentHighlightsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetSelectionRangesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDocumentLinksAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = ((IDocumentLinkResolver)provider).ResolveAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetInlayHintsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetInlineCompletionsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = ((IInlayHintResolver)provider).ResolveAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetCodeLensesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = ((ICodeLensResolver)provider).ResolveAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDocumentColorsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetColorPresentationsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetLinkedEditingRangesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetInlineValuesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.PrepareCallHierarchyAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetIncomingCallsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetOutgoingCallsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.PrepareTypeHierarchyAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetSupertypesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetSubtypesAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetRenameEditsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.PrepareRenameAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetFormattingEditsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetRangeFormattingEditsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetOnTypeFormattingEditsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetSignatureHelpAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetDocumentSymbolsAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = provider.GetCodeActionsAsync(null!));
		Assert.IsEmpty(client.GetSentMethodNames());
	}

	[TestMethod]
	public void TheSourceMembers_WithANullDocumentUri_ThrowArgumentNullException()
	{
		using FakeLanguageServerClient client = CreateClient();

		using LanguageServerFeatureProvider provider = TestProviders.Create([s_workspaceRoot], client);

		Assert.ThrowsExactly<ArgumentNullException>(() => provider.GetDiagnostics(null!).Diagnostics);
		Assert.ThrowsExactly<ArgumentNullException>(() => provider.GetSemanticTokens(null!));
	}
}
