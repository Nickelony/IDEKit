using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

public sealed partial class LanguageServerFeatureProvider
	: ICompletionTriggerCharacters,
		IOnTypeFormattingTriggerCharacters,
		ISignatureHelpTriggerCharacters,
		ICodeActionResolver,
		ICodeActionCommandRunner,
		IWorkspaceSymbolStreamingProvider,
		IWorkspaceSymbolResolver,
		IWorkspaceSymbolReadiness,
		IDocumentLinkResolver,
		IInlayHintProvider,
		IInlayHintResolver,
		IInlineCompletionProvider,
		ICodeLensProvider,
		ICodeLensResolver,
		IDocumentColorProvider,
		IColorPresentationProvider,
		ILinkedEditingRangeProvider,
		IInlineValueProvider,
		ICallHierarchyProvider,
		ITypeHierarchyProvider,
		IFeatureRefreshSource,
		IWorkspaceDiagnosticsSource,
		IWorkspaceFolderTarget,
		IWillSaveTarget,
		IFileOperationTarget,
		ISemanticTokensRangeTarget
{
	/// <inheritdoc/>
	/// <remarks>
	/// The list is the entries of one character of the negotiated
	/// <see cref="LanguageServerFeatureProviderCapabilities.CompletionTriggerCharacters"/>, so it is empty while the provider is not available.
	/// </remarks>
	IReadOnlyList<char> ICompletionTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(Capabilities.CompletionTriggerCharacters);

	/// <inheritdoc/>
	/// <remarks>
	/// The list is the entries of one character of the negotiated
	/// <see cref="LanguageServerFeatureProviderCapabilities.SignatureHelpTriggerCharacters"/>, so it is empty while the provider is not available.
	/// </remarks>
	IReadOnlyList<char> ISignatureHelpTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(Capabilities.SignatureHelpTriggerCharacters);

	/// <inheritdoc/>
	/// <remarks>
	/// The list is the entries of one character of the negotiated
	/// <see cref="LanguageServerFeatureProviderCapabilities.SignatureHelpRetriggerCharacters"/>, so it is empty while the provider is not available.
	/// </remarks>
	IReadOnlyList<char> ISignatureHelpTriggerCharacters.RetriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(Capabilities.SignatureHelpRetriggerCharacters);

	/// <inheritdoc/>
	/// <remarks>
	/// Every call sends a fresh <c>textDocument/completion</c> request.
	/// The server's <c>isIncomplete</c> flag is not acted upon because the provider keeps no completion-list cache:
	/// each refresh (keystroke or manual trigger) already re-queries the server, which satisfies the protocol
	/// requirement to re-fetch incomplete lists.
	/// </remarks>
	public Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Completion.GetCompletionItemsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Hover.GetHoverAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A language server resolves a definition by position, so the provider
	/// uses <see cref="DefinitionRequest.SymbolOffset"/> and ignores the symbol name and the discriminator.
	/// A request without a symbol offset has nothing to send and resolves to <see langword="null"/>.
	/// The returned location always names its document, including a definition inside the requested document,
	/// so the navigation helpers hand every result to the host's cross-file callback instead of moving
	/// the caret themselves.
	/// </remarks>
	public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Definition.GetDefinitionAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>typeDefinitionProvider</c>, and resolves by position
	/// like <see cref="GetDefinitionAsync"/>.
	/// </remarks>
	public Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.RelatedDefinitions.GetTypeDefinitionAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>declarationProvider</c>, and resolves by position
	/// like <see cref="GetDefinitionAsync"/>.
	/// </remarks>
	public Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.RelatedDefinitions.GetDeclarationAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>implementationProvider</c>,
	/// and resolves by position like <see cref="GetDefinitionAsync"/>. A location in the requested document
	/// carries no URI, as a definition does.
	/// </remarks>
	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.RelatedDefinitions.GetImplementationsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.References.GetReferencesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Rename.PrepareRenameAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<RenameResult> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Rename.GetRenameEditsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Formatting.GetFormattingEditsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>documentHighlightProvider</c>, and the ranges of the answer
	/// address the text of the request.
	/// </remarks>
	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.DocumentHighlights.GetDocumentHighlightsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>selectionRangeProvider</c>, and answers the chain
	/// of the server for the requested offset with the steps that do not hold the one before them left out.
	/// </remarks>
	public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.SelectionRanges.GetSelectionRangesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>documentLinkProvider</c>, and answers a link without a target
	/// when the server leaves it to <c>documentLink/resolve</c>. A link whose range or target the provider cannot read
	/// is left out.
	/// </remarks>
	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.DocumentLinks.GetDocumentLinksAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>documentLink/resolve</c> with the link as the server listed it, and only for a link
	/// without a target, when the server advertises the request. A link that this provider did not list,
	/// a link that an earlier connection listed, a resolution that fails and an answer without a target return
	/// the link unchanged, and the first two send no request.
	/// </remarks>
	Task<DocumentLink> IDocumentLinkResolver.ResolveAsync(DocumentLink link, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(link);
		return Composition.DocumentLinks.ResolveAsync(link, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>inlayHintProvider</c>, for the range of the request.
	/// A hint without a position or without label text is left out, and a hint the server lists without its tooltip
	/// stays resolvable through <c>inlayHint/resolve</c>.
	/// </remarks>
	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.InlayHints.GetInlayHintsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>inlayHint/resolve</c> with the hint as the server listed it, and only for a hint
	/// without a tooltip, when the server advertises the request. A hint that this provider did not list,
	/// a hint that an earlier connection listed, a resolution that fails and an answer without a tooltip return
	/// the hint unchanged, and the first two send no request.
	/// </remarks>
	Task<InlayHint> IInlayHintResolver.ResolveAsync(InlayHint hint, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(hint);
		return Composition.InlayHints.ResolveAsync(hint, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>inlineCompletionProvider</c>.
	/// A suggestion without insert text, or with a range that does not convert, is left out, and a response of JSON
	/// <c>null</c> is an empty list. A snippet stays a snippet for the controller to expand.
	/// </remarks>
	public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.InlineCompletions.GetInlineCompletionsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>codeLensProvider</c>. A lens without a usable range
	/// is left out, and a lens the server lists without a command stays resolvable through <c>codeLens/resolve</c>.
	/// A command that the server does not execute leaves the lens as text without a command.
	/// </remarks>
	public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.CodeLenses.GetCodeLensesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>codeLens/resolve</c>
	/// with the lens as the server listed it, and only for a lens without text, when the server advertises the request.
	/// A lens that this provider did not list, a lens that an earlier connection listed, a resolution that fails
	/// and an answer without text return the lens unchanged, and the first two send no request.
	/// </remarks>
	Task<CodeLens> ICodeLensResolver.ResolveAsync(CodeLens lens, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lens);
		return Composition.CodeLenses.ResolveAsync(lens, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>colorProvider</c>. An entry without a usable range or color
	/// is left out, and a channel beyond the range from 0 to 1 is clamped into it.
	/// </remarks>
	public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.DocumentColors.GetDocumentColorsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>colorProvider</c>. A presentation without a label,
	/// or with an edit it cannot place, is left out, and a presentation without an edit replaces the range
	/// of the request with its label.
	/// </remarks>
	public Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.DocumentColors.GetColorPresentationsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>linkedEditingRangeProvider</c>,
	/// at the caret offset of the request. An answer with fewer than two ranges, or with a range it cannot place,
	/// links nothing and answers <see langword="null"/>.
	/// </remarks>
	public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.LinkedEditing.GetLinkedEditingRangesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>inlineValueProvider</c>. An entry without a usable range,
	/// or without any text to show, look up or evaluate, is left out. The provider raises
	/// <see cref="FeatureRefreshKind.InlineValues"/> when the server sends <c>workspace/inlineValue/refresh</c>.
	/// </remarks>
	public Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.InlineValues.GetInlineValuesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>callHierarchyProvider</c>.
	/// An item without a usable name, kind, URI or range is left out.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Hierarchy.PrepareCallHierarchyAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>callHierarchy/incomingCalls</c>
	/// with the item as the server listed it. An item that this provider did not list
	/// and an item that an earlier connection listed get <see langword="null"/> and send no request, because the data
	/// of an item means something only to the connection that listed it. A request that fails or times out gets
	/// <see langword="null"/> too.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);
		return Composition.Hierarchy.GetIncomingCallsAsync(item, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>callHierarchy/outgoingCalls</c> under the rules of <see cref="GetIncomingCallsAsync"/>.
	/// The call ranges of an answer lie in the document of the item that was expanded.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);
		return Composition.Hierarchy.GetOutgoingCallsAsync(item, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>typeHierarchyProvider</c>.
	/// An item without a usable name, kind, URI or range is left out.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Hierarchy.PrepareTypeHierarchyAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>typeHierarchy/supertypes</c> under the rules of <see cref="GetIncomingCallsAsync"/>.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);
		return Composition.Hierarchy.GetSupertypesAsync(item, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>typeHierarchy/subtypes</c> under the rules of <see cref="GetIncomingCallsAsync"/>.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);
		return Composition.Hierarchy.GetSubtypesAsync(item, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The event is raised when the server sends a refresh request for inlay hints, code lenses or inline values,
	/// and when it registers one of those features at run time. Handlers run on a thread of the client's,
	/// so they marshal to their own thread and return quickly.
	/// </remarks>
	public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested
	{
		add => Composition.Events.FeatureRefreshRequested += value;
		remove => Composition.Events.FeatureRefreshRequested -= value;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>documentRangeFormattingProvider</c>. The range converts
	/// to the server's line and character positions with the line terminators the server counts.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Formatting.GetRangeFormattingEditsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider asks only a server that advertises <c>documentOnTypeFormattingProvider</c>. The caret offset
	/// converts to the position the server expects, after the typed character.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.Formatting.GetOnTypeFormattingEditsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The list is the entries of one character of the negotiated
	/// <see cref="LanguageServerFeatureProviderCapabilities.OnTypeFormattingTriggerCharacters"/>, so it is empty while the provider is not available.
	/// </remarks>
	IReadOnlyList<char> IOnTypeFormattingTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(Capabilities.OnTypeFormattingTriggerCharacters);

	/// <inheritdoc/>
	public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.SignatureHelp.GetSignatureHelpAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider answers the whole outline of the server. A server that does not list symbols, a request that fails
	/// and a request that gets no answer are <see langword="null"/>, and a document that has no symbols is an empty list.
	/// </remarks>
	public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.DocumentSymbols.GetDocumentSymbolsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The provider reads the line members of each range only, because it advertises <c>lineFoldingOnly</c>,
	/// and it drops a range with a negative line or an end line before its start line.
	/// </para>
	/// <para>
	/// A request that fails, times out or is cut off by a restart, a server that does not advertise the request,
	/// and a <see langword="null"/> answer all return <see langword="null"/>, so a host keeps the folds it shows.
	/// A server that has nothing to fold answers an empty list.
	/// </para>
	/// </remarks>
	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.FoldingRanges.GetFoldingRangesAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The provider sends <c>workspace/symbol</c> to its own server when the server advertises the request.
	/// A search starts a stopped server, as a request for a document does, and answers once the server has initialized:
	/// the wait is bounded by <see cref="LanguageServerFeatureProviderOptions.RequestTimeout"/> and an empty
	/// list ends it, while the start goes on.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The start does not take <paramref name="cancellationToken"/>, so a newer search that cancels the older
	/// one does not cancel the start.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The provider sends no partial-result token, so the server answers the whole list, and it drops a symbol
	/// whose URI no document can have. The server filters by the query.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host that lists the symbols while the server is still answering asks
	/// through <see cref="IWorkspaceSymbolStreamingProvider"/> instead.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host that searches several servers asks each provider and merges the answers, because one provider serves
	/// one server.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.WorkspaceSymbols.GetWorkspaceSymbolsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The provider sends a partial-result token with <c>workspace/symbol</c>, and a server that streams answers
	/// in <c>$/progress</c> notifications that the provider reports batch by batch, whatever the server advertised,
	/// because the protocol has no capability for partial results. The provider reports a batch only after it dropped
	/// the symbols whose URI no document can have, and it returns the batches followed by the symbols of the response,
	/// which a server that streams leaves empty.
	/// </para>
	/// <para>
	/// A server that ignores the token answers the whole
	/// list in its response, and the provider reports nothing. A batch that arrives after the response is dropped.
	/// The rest is as <see cref="GetWorkspaceSymbolsAsync(WorkspaceSymbolRequest, CancellationToken)"/> says.
	/// </para>
	/// </remarks>
	public Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		return Composition.WorkspaceSymbols.StreamWorkspaceSymbolsAsync(request, progress, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>workspaceSymbol/resolve</c> with the symbol as the server listed it, and only for a symbol
	/// without a range, when the server advertises the request. A symbol that this provider did not list,
	/// a symbol that an earlier connection listed, a resolution that fails and an answer without a range return
	/// the symbol unchanged, and the first two send no request.
	/// </remarks>
	Task<WorkspaceSymbol> IWorkspaceSymbolResolver.ResolveAsync(WorkspaceSymbol symbol, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(symbol);
		return Composition.WorkspaceSymbols.ResolveAsync(symbol, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider is loading while the server has begun a unit of work with <c>$/progress</c>
	/// and not ended it, such as the load of its projects. A lost connection ends the work it began.
	/// A provider over a client that was handed in sees no reports, so it never loads.
	/// </remarks>
	bool IWorkspaceSymbolReadiness.IsLoading => WorkDone.IsWorking;

	/// <inheritdoc/>
	Task IWorkspaceSymbolReadiness.WaitUntilLoadedAsync(CancellationToken cancellationToken) => WorkDone.WaitUntilIdleAsync(cancellationToken);

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The protocol context carries the diagnostics of <see cref="CodeActionRequest.Diagnostics"/> when the
	/// request names them, and the kinds of <see cref="CodeActionRequest.Only"/>. Otherwise, the provider reconstructs
	/// the diagnostics from the ones it has cached for the requested range, and only when the cached snapshot matches
	/// the request's <c>DocumentText</c> exactly.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A diagnostic whose range touches the requested range counts, so a caret at either end of a diagnostic
	/// includes it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Because a server derives its quick-fix family from that context, quick fixes become available once diagnostics
	/// for the request's exact content have been published, and an empty context is sent when they have not.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An action is kept when it carries an edit, a command that the server lists in its <c>executeCommandProvider</c>,
	/// or resolve data for a server that resolves actions. The host resolves the last kind
	/// through <see cref="ICodeActionResolver"/> and runs a command through <see cref="ICodeActionCommandRunner"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An action with a command the server does not execute is omitted, because the server expects the client
	/// to interpret that command.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return Composition.CodeActions.GetCodeActionsAsync(request, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>codeAction/resolve</c> with the action as the server offered it, and only when the server
	/// advertises the request and the document still holds the text the action was offered for. It discards the answer
	/// when the document changed while the server computed it. An action that this provider did not offer,
	/// or whose resolution fails, comes back unchanged.
	/// </remarks>
	Task<CodeAction> ICodeActionResolver.ResolveAsync(CodeAction action, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(action);
		return Composition.CodeActions.ResolveAsync(action, cancellationToken);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The provider sends <c>workspace/executeCommand</c> for a command that the server lists
	/// in its <c>executeCommandProvider</c>. The server may ask the host to apply an edit while it runs the command,
	/// which reaches the host through <see cref="LanguageServerFeatureProviderHooks.ApplyWorkspaceEditAsync"/>.
	/// The provider sends the command once. The request has no timeout, so a command that runs long is not abandoned,
	/// and a connection that ends before the server answers is not followed by a second send, because the server
	/// may already have run the command; the call then returns <see langword="false"/>.
	/// </remarks>
	Task<bool> ICodeActionCommandRunner.TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(command);
		return Composition.CodeActions.TryRunAsync(command, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason reason,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		return Composition.WillSave.GetWillSaveEditsAsync(documentUri, documentText, reason, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkspaceEdit?> WillRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(files);
		return Composition.FileOperations.GetWillRunEditsAsync(kind, files, cancellationToken);
	}

	/// <inheritdoc/>
	public Task DidRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(files);
		return Composition.FileOperations.SendDidRunAsync(kind, files, cancellationToken);
	}

	/// <inheritdoc/>
	public Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, TextRange range, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return Composition.SemanticTokensSource.RequestRangeAsync(documentUri, range.Offset, range.EndOffset, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkspaceFolderChangeOutcome> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
		return ChangeWorkspaceFolderAsync(static (client, path, token) => client.AddWorkspaceFolderAsync(path, token), folderPath, cancellationToken);
	}

	/// <inheritdoc/>
	public Task<WorkspaceFolderChangeOutcome> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

		return ChangeWorkspaceFolderAsync(
			static (client, path, token) => client.RemoveWorkspaceFolderAsync(path, token),
			folderPath,
			cancellationToken
		);
	}

	private async Task<WorkspaceFolderChangeOutcome> ChangeWorkspaceFolderAsync(
		Func<ILanguageServerClient, string, CancellationToken, Task<bool>> changeAsync,
		string folderPath,
		CancellationToken cancellationToken
	)
	{
		if (cancellationToken.IsCancellationRequested)
			return WorkspaceFolderChangeOutcome.Canceled;

		if (IsClientEnded || _client is not { } client)
			return WorkspaceFolderChangeOutcome.Unavailable;

		try
		{
			// The client observes the token only while it waits for the change gate and tells the server of a change that applied,
			// so a token that is canceled afterwards leaves the answer as it is.
			bool changed = await changeAsync(client, folderPath, cancellationToken).ConfigureAwait(false);

			return changed ? WorkspaceFolderChangeOutcome.Applied : WorkspaceFolderChangeOutcome.Unchanged;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return WorkspaceFolderChangeOutcome.Canceled;
		}
		catch (ObjectDisposedException)
		{
			// The client ended between the check and the call, and the contract answers a provider without a server as unavailable.
			return WorkspaceFolderChangeOutcome.Unavailable;
		}
	}

	/// <summary>
	/// Sends a server-specific request about a document, such as an extension that the language server defines.
	/// </summary>
	/// <typeparam name="TResult">The type of the parsed answer.</typeparam>
	/// <param name="request">
	/// The method, the document and the delegates that build the parameters and parse the answer.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The answer that <see cref="DocumentRequest{TResult}.ParseResponse"/> parsed, or its fallback value.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// The request takes the path of the built-in requests: it starts a stopped server, synchronizes the document
	/// before it sends, waits its turn on the document's lane and runs under the request timeout
	/// and the restart policy. A document whose scheme the profile does not serve returns the fallback value.
	/// </remarks>
	public Task<TResult> SendDocumentRequestAsync<TResult>(DocumentRequest<TResult> request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return Composition.RequestPipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,
			request: request.ToDescriptor(),
			cancellationToken
		);
	}
}
