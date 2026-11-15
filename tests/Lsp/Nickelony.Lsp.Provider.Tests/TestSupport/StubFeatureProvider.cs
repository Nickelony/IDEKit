using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// A provider that answers each call from a table of the test and records the call,
/// over every contract that the composite reads. A call without a handler answers what an idle provider does: an empty list, <see langword="null"/>,
/// <see langword="false"/> or the empty capabilities.
/// </summary>
internal sealed class StubFeatureProvider
	: ILanguageServerFeatureProvider,
		ICodeActionResolver,
		ICodeActionCommandRunner,
		ICompletionTriggerCharacters,
		ISignatureHelpTriggerCharacters,
		IOnTypeFormattingTriggerCharacters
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

	public LanguageServerFeatureProviderCapabilities Capabilities { get; set; } = LanguageServerFeatureProviderCapabilities.None;

	public int DisposeCount { get; private set; }

	/// <summary>An exception that disposal throws after it counts, or <see langword="null"/> for a disposal that succeeds.</summary>
	public Exception? DisposeFailure { get; set; }

	/// <summary>Indicates whether any event of the provider has a subscriber.</summary>
	public bool HasSubscribers =>
		StartupFailed is not null
		|| WorkspaceFileWatchFailed is not null
		|| CapabilitiesChanged is not null
		|| DiagnosticsUpdated is not null
		|| SemanticTokensUpdated is not null;

	public event EventHandler<StartupFailedEventArgs>? StartupFailed;

	public event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed;

	public event EventHandler? CapabilitiesChanged;

	public event EventHandler<DiagnosticsUpdatedEventArgs>? DiagnosticsUpdated;

	public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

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

	public void RaiseDiagnosticsUpdated(object? sender, DiagnosticsUpdatedEventArgs eventArgs) => DiagnosticsUpdated?.Invoke(sender, eventArgs);

	public void RaiseSemanticTokensUpdated(object? sender, SemanticTokensUpdatedEventArgs eventArgs) =>
		SemanticTokensUpdated?.Invoke(sender, eventArgs);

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

	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetImplementationsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DefinitionLocation>>([]));

	public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSignatureHelpAsync), [request, cancellationToken], Task.FromResult<SignatureHelpInformation?>(null));

	public Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetCodeActionsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<CodeAction>>([]));

	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDocumentSymbolsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentSymbol>>([]));

	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(WorkspaceSymbolRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetWorkspaceSymbolsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]));

	public Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetReferencesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<ReferenceLocation>>([]));

	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(DocumentHighlightRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDocumentHighlightsAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentHighlight>>([]));

	public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetSelectionRangesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<TextRange>>([]));

	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetDocumentLinksAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<DocumentLink>?>(null));

	public Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(PrepareRenameAsync), [request, cancellationToken], Task.FromResult(RenamePreparationResult.Unsupported()));

	public Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetRenameEditsAsync), [request, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task<WorkspaceEdit?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetFormattingEditsAsync), [request, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task<WorkspaceEdit?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetRangeFormattingEditsAsync), [request, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetOnTypeFormattingEditsAsync), [request, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default) =>
		Run(nameof(GetFoldingRangesAsync), [request, cancellationToken], Task.FromResult<IReadOnlyList<FoldingRange>?>(null));

	public IReadOnlyList<Diagnostic> GetDiagnostics(DocumentUri documentUri) =>
		Run(nameof(GetDiagnostics), [documentUri], (IReadOnlyList<Diagnostic>)[]);

	public DiagnosticsSnapshot GetDiagnosticsSnapshot(DocumentUri documentUri) =>
		Run(nameof(GetDiagnosticsSnapshot), [documentUri], new DiagnosticsSnapshot(GetDiagnostics(documentUri), version: null));

	public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri) =>
		Run(nameof(GetSemanticTokens), [documentUri], SemanticTokensSnapshot.Empty);

	public Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, int startOffset, int endOffset, CancellationToken cancellationToken = default) =>
		Run(nameof(RequestSemanticTokensForRangeAsync), [documentUri, startOffset, endOffset, cancellationToken], Task.CompletedTask);

	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(OpenDocument), [documentUri, documentText, documentVersion], null);

	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(UpdateDocument), [documentUri, documentText, documentVersion], null);

	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) =>
		Run<object?>(nameof(RenameDocument), [oldDocumentUri, newDocumentUri, documentText, documentVersion], null);

	public void CloseDocument(DocumentUri documentUri) => Run<object?>(nameof(CloseDocument), [documentUri], null);

	public void SaveDocument(DocumentUri documentUri) => Run<object?>(nameof(SaveDocument), [documentUri], null);

	public Task<bool> AddWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default) =>
		Run(nameof(AddWorkspaceFolderAsync), [directoryPath, cancellationToken], Task.FromResult(false));

	public Task<bool> RemoveWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default) =>
		Run(nameof(RemoveWorkspaceFolderAsync), [directoryPath, cancellationToken], Task.FromResult(false));

	public Task<WorkspaceEdit?> WillSaveDocumentAsync(DocumentUri documentUri, string documentText, DocumentSaveKind kind, CancellationToken cancellationToken = default) =>
		Run(nameof(WillSaveDocumentAsync), [documentUri, documentText, kind, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task<WorkspaceEdit?> WillRunFileOperationAsync(FileOperationKind kind, IReadOnlyList<FileOperationDescriptor> files, CancellationToken cancellationToken = default) =>
		Run(nameof(WillRunFileOperationAsync), [kind, files, cancellationToken], Task.FromResult<WorkspaceEdit?>(null));

	public Task DidRunFileOperationAsync(FileOperationKind kind, IReadOnlyList<FileOperationDescriptor> files, CancellationToken cancellationToken = default) =>
		Run(nameof(DidRunFileOperationAsync), [kind, files, cancellationToken], Task.CompletedTask);

	public Task<CodeAction> ResolveAsync(CodeAction action, CancellationToken cancellationToken = default) =>
		Run(nameof(ResolveAsync), [action, cancellationToken], Task.FromResult(action));

	public Task<bool> TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken = default) =>
		Run(nameof(TryRunAsync), [command, cancellationToken], Task.FromResult(false));

	IReadOnlyList<string> ICompletionTriggerCharacters.TriggerCharacters => Capabilities.CompletionTriggerCharacters;

	IReadOnlyList<string> ISignatureHelpTriggerCharacters.TriggerCharacters => Capabilities.SignatureHelpTriggerCharacters;

	IReadOnlyList<string> ISignatureHelpTriggerCharacters.RetriggerCharacters => Capabilities.SignatureHelpRetriggerCharacters;

	IReadOnlyList<string> IOnTypeFormattingTriggerCharacters.TriggerCharacters => Capabilities.OnTypeFormattingTriggerCharacters;

	private TResult Run<TResult>(string method, object?[] arguments, TResult fallback)
	{
		lock (_calls)
			_calls.Add(method);

		return _handlers.TryGetValue(method, out Func<object?[], object?>? handler) ? (TResult)handler(arguments)! : fallback;
	}
}
