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
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// A provider
/// that answers each call from a table of the test and records the call, over every contract that the composite reads.
/// A call without a handler answers what an idle provider does: an empty list, <see langword="null"/>,
/// <see langword="false"/> or the empty capabilities.
/// </summary>
internal sealed class StubFeatureProvider
	: ILanguageServerFeatureProvider,
		ICodeActionResolver,
		ICodeActionCommandRunner,
		ICompletionTriggerCharacters,
		ISignatureHelpTriggerCharacters,
		IOnTypeFormattingTriggerCharacters,
		ICodeLensResolver,
		IInlayHintResolver,
		IDocumentLinkResolver,
		IWorkspaceSymbolResolver,
		ILanguageServerLifecycleTarget
{
	private readonly Dictionary<string, Func<object?[], object?>> _handlers = new(StringComparer.Ordinal);
	private readonly List<string> _calls = [];

	/// <summary>The names of the methods called, in order.</summary>
	public IReadOnlyList<string> Calls
	{
		get
		{
			lock (_calls)
				return [.. _calls];
		}
	}

	public bool IsAvailable { get; set; }

	/// <summary>Whether the member reports that it is loading.</summary>
	public bool IsLoading { get; set; }

	public LanguageServerFeatureProviderCapabilities Capabilities { get; set; } = LanguageServerFeatureProviderCapabilities.None;

	public int DisposeCount { get; private set; }

	/// <summary>
	/// An exception that disposal throws after it counts, or <see langword="null"/> for a disposal that succeeds.
	/// </summary>
	public Exception? DisposeFailure { get; set; }

	/// <summary>Indicates whether any event of the provider has a subscriber.</summary>
	public bool HasSubscribers =>
		StartupFailed is not null
		|| WorkspaceFileWatchFailed is not null
		|| CapabilitiesChanged is not null
		|| DiagnosticsChanged is not null
		|| SemanticTokensChanged is not null
		|| WorkspaceDiagnosticsChanged is not null
		|| FeatureRefreshRequested is not null;

	public event EventHandler<StartupFailedEventArgs>? StartupFailed;

	public event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed;

	public event EventHandler? CapabilitiesChanged;

	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged;

	public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested;

	/// <summary>Registers the answer of an asynchronous method, which is called by its name.</summary>
	public StubFeatureProvider Answer<TResult>(string method, TResult result) => Answer(method, _ => result);

	/// <summary>Registers the answer of an asynchronous method from the arguments of the call.</summary>
	public StubFeatureProvider Answer<TResult>(string method, Func<object?[], TResult> answer)
	{
		_handlers[method] = arguments => Task.FromResult(answer(arguments));
		return this;
	}

	/// <summary>Registers the answer of a synchronous method.</summary>
	public StubFeatureProvider Return(string method, object? result)
	{
		_handlers[method] = _ => result;
		return this;
	}

	/// <summary>Registers a method that throws when called.</summary>
	public StubFeatureProvider Fail(string method, Exception exception)
	{
		_handlers[method] = _ => throw exception;
		return this;
	}

	/// <summary>Registers the whole result of a method, a task included, from the arguments of the call.</summary>
	public StubFeatureProvider Handle(string method, Func<object?[], object?> handler)
	{
		_handlers[method] = handler;
		return this;
	}

	public void RaiseStartupFailed(object? sender, StartupFailedEventArgs eventArgs) => StartupFailed?.Invoke(sender, eventArgs);

	public void RaiseWorkspaceFileWatchFailed(object? sender, WorkspaceFileWatchFailedEventArgs eventArgs) =>
		WorkspaceFileWatchFailed?.Invoke(sender, eventArgs);

	public void RaiseCapabilitiesChanged(object? sender) => CapabilitiesChanged?.Invoke(sender, EventArgs.Empty);

	public void RaiseDiagnosticsChanged(object? sender, DiagnosticsChangedEventArgs eventArgs) => DiagnosticsChanged?.Invoke(sender, eventArgs);

	public void RaiseSemanticTokensChanged(object? sender, SemanticTokensChangedEventArgs eventArgs) =>
		SemanticTokensChanged?.Invoke(sender, eventArgs);

	public void RaiseWorkspaceDiagnosticsChanged(object? sender, WorkspaceDiagnosticsChangedEventArgs eventArgs) =>
		WorkspaceDiagnosticsChanged?.Invoke(sender, eventArgs);

	public void RaiseFeatureRefreshRequested(object? sender, FeatureRefreshRequestedEventArgs eventArgs) =>
		FeatureRefreshRequested?.Invoke(sender, eventArgs);

	public void Dispose()
	{
		DisposeCount++;

		if (DisposeFailure is not null)
			throw DisposeFailure;
	}

	public ValueTask DisposeAsync()
	{
		DisposeCount++;
		return DisposeFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeFailure);
	}

	public Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetCompletionItemsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<CompletionItem>>([]));

	public Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetHoverAsync), [request, cancellationToken], Task.FromResult<HoverInformation?>(null));

	public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDefinitionAsync), [request, cancellationToken], Task.FromResult<DefinitionLocation?>(null));

	public Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetTypeDefinitionAsync), [request, cancellationToken], Task.FromResult<DefinitionLocation?>(null));

	public Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDeclarationAsync), [request, cancellationToken], Task.FromResult<DefinitionLocation?>(null));

	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		return Run(nameof(GetImplementationsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DefinitionLocation>>([]));
	}

	public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSignatureHelpAsync), [request, cancellationToken], Task.FromResult<SignatureHelpInformation?>(null));

	public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetCodeActionsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<CodeAction>>([]));

	public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		return Run(nameof(GetDocumentSymbolsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentSymbol>?>(null));
	}

	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(GetWorkspaceSymbolsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]));
	}

	public Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetReferencesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<ReferenceLocation>>([]));

	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(GetDocumentHighlightsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentHighlight>>([]));
	}

	public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSelectionRangesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<TextRange>>([]));

	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDocumentLinksAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentLink>?>(null));

	public Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(PrepareRenameAsync), [request, cancellationToken], Task.FromResult(RenamePreparationResult.Unsupported()));

	public Task<RenameResult> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetRenameEditsAsync), [request, cancellationToken], Task.FromResult(RenameResult.Unsupported()));

	public Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetFormattingEditsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<TextEdit>?>(null));

	public Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetRangeFormattingEditsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<TextEdit>?>(null));

	public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetOnTypeFormattingEditsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<TextEdit>?>(null));

	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetFoldingRangesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<FoldingRange>?>(null));

	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri) => Run(nameof(GetDiagnostics), [documentUri], DiagnosticsSnapshot.Empty);

	public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri) =>
		Run(nameof(GetSemanticTokens), [documentUri], SemanticTokensSnapshot.Empty);

	public Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, TextRange range, CancellationToken cancellationToken = default) =>
		Run(nameof(RequestSemanticTokensForRangeAsync), [documentUri, range, cancellationToken], Task.CompletedTask);

	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(OpenDocument), [documentUri, documentText, documentVersion], null);

	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(UpdateDocument), [documentUri, documentText, documentVersion], null);

	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(RenameDocument), [oldDocumentUri, newDocumentUri, documentText, documentVersion], null);

	public void CloseDocument(DocumentUri documentUri) => Run<object?>(nameof(CloseDocument), [documentUri], null);

	public void MarkDocumentSaved(DocumentUri documentUri) => Run<object?>(nameof(MarkDocumentSaved), [documentUri], null);

	public Task<WorkspaceFolderChangeOutcome> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default) =>
		Run(nameof(AddWorkspaceFolderAsync), [folderPath, cancellationToken], Task.FromResult(WorkspaceFolderChangeOutcome.Unavailable));

	public Task<bool> RestartServerAsync(CancellationToken cancellationToken = default) =>
		Run(nameof(RestartServerAsync), [cancellationToken], Task.FromResult(false));

	public Task SetTraceAsync(ServerTraceMode level, CancellationToken cancellationToken = default) =>
		Run(nameof(SetTraceAsync), [level, cancellationToken], Task.CompletedTask);

	public Task<WorkspaceFolderChangeOutcome> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default) =>
		Run(nameof(RemoveWorkspaceFolderAsync), [folderPath, cancellationToken], Task.FromResult(WorkspaceFolderChangeOutcome.Unavailable));

	public Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason reason,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(WillSaveDocumentAsync), [documentUri, documentText, reason, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));
	}

	public Task<WorkspaceEdit?> WillRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(WillRunFileOperationAsync), [kind, files, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));
	}

	public Task DidRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(DidRunFileOperationAsync), [kind, files, cancellationToken], Task.CompletedTask);
	}

	public Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	)
	{
		return Run(nameof(StreamWorkspaceSymbolsAsync), [request, progress, cancellationToken], Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]));
	}

	public Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default) =>
		Run(nameof(WaitUntilLoadedAsync), [cancellationToken], Task.CompletedTask);

	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetInlayHintsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<InlayHint>?>(null));

	public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(GetInlineCompletionsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<InlineCompletionItem>?>(null));
	}

	public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetCodeLensesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<CodeLens>?>(null));

	public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDocumentColorsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentColor>?>(null));

	public Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return Run(nameof(GetColorPresentationsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<ColorPresentation>>([]));
	}

	public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetLinkedEditingRangesAsync), [request, cancellationToken], Task.FromResult<LinkedEditingRanges?>(null));

	public Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetInlineValuesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<InlineValue>?>(null));

	public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(PrepareCallHierarchyAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyItem>>([]));

	public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Run(nameof(GetIncomingCallsAsync), [item, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyCall>?>(null));

	public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Run(nameof(GetOutgoingCallsAsync), [item, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyCall>?>(null));

	public Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(PrepareTypeHierarchyAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyItem>>([]));

	public Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSupertypesAsync), [item, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyItem>?>(null));

	public Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSubtypesAsync), [item, cancellationToken], Task.FromResult<IReadOnlyList<HierarchyItem>?>(null));

	public IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics()
	{
		return Run(
			nameof(GetWorkspaceDiagnostics),
			[],
			(IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>)new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>()
		);
	}

	public Task<CodeAction> ResolveAsync(CodeAction action, CancellationToken cancellationToken = default) =>
		Run(nameof(ResolveAsync), [action, cancellationToken], Task.FromResult(action));

	public Task<bool> TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken = default) =>
		Run(nameof(TryRunAsync), [command, cancellationToken], Task.FromResult(false));

	Task<CodeLens> ICodeLensResolver.ResolveAsync(CodeLens lens, CancellationToken cancellationToken) =>
		Run(nameof(ICodeLensResolver.ResolveAsync) + "CodeLens", [lens, cancellationToken], Task.FromResult(lens));

	Task<InlayHint> IInlayHintResolver.ResolveAsync(InlayHint hint, CancellationToken cancellationToken) =>
		Run(nameof(IInlayHintResolver.ResolveAsync) + "InlayHint", [hint, cancellationToken], Task.FromResult(hint));

	Task<DocumentLink> IDocumentLinkResolver.ResolveAsync(DocumentLink link, CancellationToken cancellationToken) =>
		Run(nameof(IDocumentLinkResolver.ResolveAsync) + "DocumentLink", [link, cancellationToken], Task.FromResult(link));

	Task<WorkspaceSymbol> IWorkspaceSymbolResolver.ResolveAsync(WorkspaceSymbol symbol, CancellationToken cancellationToken) =>
		Run(nameof(IWorkspaceSymbolResolver.ResolveAsync) + "WorkspaceSymbol", [symbol, cancellationToken], Task.FromResult(symbol));

	IReadOnlyList<char> ICompletionTriggerCharacters.TriggerCharacters => TriggerCharacterConversion.ToCharacters(Capabilities.CompletionTriggerCharacters);

	IReadOnlyList<char> ISignatureHelpTriggerCharacters.TriggerCharacters => TriggerCharacterConversion.ToCharacters(Capabilities.SignatureHelpTriggerCharacters);

	IReadOnlyList<char> ISignatureHelpTriggerCharacters.RetriggerCharacters => TriggerCharacterConversion.ToCharacters(Capabilities.SignatureHelpRetriggerCharacters);

	IReadOnlyList<char> IOnTypeFormattingTriggerCharacters.TriggerCharacters => TriggerCharacterConversion.ToCharacters(Capabilities.OnTypeFormattingTriggerCharacters);

	private TResult Run<TResult>(string method, object?[] arguments, TResult fallback)
	{
		lock (_calls)
			_calls.Add(method);

		return _handlers.TryGetValue(method, out Func<object?[], object?>? handler) ? (TResult)handler(arguments)! : fallback;
	}
}
