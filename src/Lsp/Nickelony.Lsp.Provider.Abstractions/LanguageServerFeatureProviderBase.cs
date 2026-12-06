using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Folding;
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
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>
/// A base for a fake, a decorator or a partial provider of <see cref="ILanguageServerFeatureProvider"/>: every member
/// answers the documented fallback of a provider that has no server, so a subclass overrides only the features it serves.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IsAvailable"/> is <see langword="false"/>, <see cref="Capabilities"/> is
/// <see cref="LanguageServerFeatureProviderCapabilities.None"/>, a request answers an empty list, <see langword="null"/>
/// or the unsupported result of its feature, the document, folder and file-operation calls do nothing, and no event
/// is raised. A subclass that serves an event raises it through the protected <c>Raise</c> member of that event.
/// </para>
/// <para>
/// The class implements the feature interfaces of <see cref="ILanguageServerFeatureProvider"/> only. A sibling that a host
/// reads with a type test, such as <see cref="ICodeActionResolver"/> or <see cref="IInlayHintResolver"/>, stays opt-in:
/// a subclass that serves it implements the sibling itself. A feature that is added to the provider after 1.0 arrives as
/// such a sibling, so this class keeps compiling and keeps its meaning.
/// </para>
/// <para>
/// The members check no argument and observe no token. The exceptions that the inherited member docs list describe the
/// contract that an override which serves the feature keeps, not what this class does.
/// </para>
/// <para>
/// <see cref="DisposeAsync"/> calls <see cref="Dispose"/> by default, so a subclass with synchronous teardown overrides
/// only <see cref="Dispose"/> and is released by <c>await using</c> and by a composite provider. A subclass with
/// asynchronous teardown overrides both.
/// </para>
/// </remarks>
public abstract class LanguageServerFeatureProviderBase : ILanguageServerFeatureProvider
{
	/// <inheritdoc/>
	public event EventHandler<StartupFailedEventArgs>? StartupFailed;

	/// <inheritdoc/>
	public event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed;

	/// <inheritdoc/>
	public event EventHandler? CapabilitiesChanged;

	/// <inheritdoc/>
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	/// <inheritdoc/>
	public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

	/// <inheritdoc/>
	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged;

	/// <inheritdoc/>
	public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested;

	/// <summary>Raises <see cref="StartupFailed"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseStartupFailed(StartupFailedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		StartupFailed?.Invoke(this, eventArgs);
	}

	/// <summary>Raises <see cref="WorkspaceFileWatchFailed"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseWorkspaceFileWatchFailed(WorkspaceFileWatchFailedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		WorkspaceFileWatchFailed?.Invoke(this, eventArgs);
	}

	/// <summary>Raises <see cref="CapabilitiesChanged"/> with this provider as the sender.</summary>
	protected void RaiseCapabilitiesChanged() => CapabilitiesChanged?.Invoke(this, EventArgs.Empty);

	/// <summary>Raises <see cref="DiagnosticsChanged"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseDiagnosticsChanged(DiagnosticsChangedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		DiagnosticsChanged?.Invoke(this, eventArgs);
	}

	/// <summary>Raises <see cref="SemanticTokensChanged"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseSemanticTokensChanged(SemanticTokensChangedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		SemanticTokensChanged?.Invoke(this, eventArgs);
	}

	/// <summary>Raises <see cref="WorkspaceDiagnosticsChanged"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseWorkspaceDiagnosticsChanged(WorkspaceDiagnosticsChangedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		WorkspaceDiagnosticsChanged?.Invoke(this, eventArgs);
	}

	/// <summary>Raises <see cref="FeatureRefreshRequested"/> with this provider as the sender.</summary>
	/// <param name="eventArgs">The data of the event.</param>
	/// <exception cref="ArgumentNullException"><paramref name="eventArgs"/> is <see langword="null"/>.</exception>
	protected void RaiseFeatureRefreshRequested(FeatureRefreshRequestedEventArgs eventArgs)
	{
		ArgumentNullException.ThrowIfNull(eventArgs);

		FeatureRefreshRequested?.Invoke(this, eventArgs);
	}

	/// <inheritdoc/>
	public virtual bool IsAvailable => false;

	/// <inheritdoc/>
	public virtual LanguageServerFeatureProviderCapabilities Capabilities => LanguageServerFeatureProviderCapabilities.None;

	/// <inheritdoc/>
	public virtual bool IsLoading => false;

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<CompletionItem>>([]);

	/// <inheritdoc/>
	public virtual Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<HoverInformation?>(null);

	/// <inheritdoc/>
	public virtual Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<DefinitionLocation?>(null);

	/// <inheritdoc/>
	public virtual Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<DefinitionLocation?>(null);

	/// <inheritdoc/>
	public virtual Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<DefinitionLocation?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DefinitionLocation>>([]);

	/// <inheritdoc/>
	public virtual Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<SignatureHelpInformation?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<CodeAction>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DocumentSymbol>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(WorkspaceSymbolRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<ReferenceLocation>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(DocumentHighlightRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DocumentHighlight>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<TextRange>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DocumentLink>?>(null);

	/// <inheritdoc/>
	public virtual Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(RenamePreparationResult.Unsupported());

	/// <inheritdoc/>
	public virtual Task<RenameResult> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult(RenameResult.Unsupported());

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<TextEdit>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<TextEdit>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<TextEdit>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<FoldingRange>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<InlayHint>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(InlineCompletionRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<InlineCompletionItem>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<CodeLens>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<DocumentColor>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(ColorPresentationRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<ColorPresentation>>([]);

	/// <inheritdoc/>
	public virtual Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<LinkedEditingRanges?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<InlineValue>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyItem>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyItem>>([]);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyCall>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyCall>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyItem>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default) =>
		Task.FromResult<IReadOnlyList<HierarchyItem>?>(null);

	/// <inheritdoc/>
	public virtual Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	) =>
		Task.FromResult<IReadOnlyList<WorkspaceSymbol>>([]);

	/// <inheritdoc/>
	public virtual Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	public virtual DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri) => DiagnosticsSnapshot.Empty;

	/// <inheritdoc/>
	public virtual SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri) => SemanticTokensSnapshot.Empty;

	/// <inheritdoc/>
	public virtual IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics() =>
		new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>();

	/// <inheritdoc/>
	public virtual Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, TextRange range, CancellationToken cancellationToken = default) =>
		Task.CompletedTask;

	/// <inheritdoc/>
	public virtual void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) { }

	/// <inheritdoc/>
	public virtual void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null) { }

	/// <inheritdoc/>
	public virtual void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null) { }

	/// <inheritdoc/>
	public virtual void CloseDocument(DocumentUri documentUri) { }

	/// <inheritdoc/>
	public virtual void MarkDocumentSaved(DocumentUri documentUri) { }

	/// <inheritdoc/>
	public virtual Task<WorkspaceFolderChangeOutcome> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default) =>
		Task.FromResult(WorkspaceFolderChangeOutcome.Unavailable);

	/// <inheritdoc/>
	public virtual Task<WorkspaceFolderChangeOutcome> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default) =>
		Task.FromResult(WorkspaceFolderChangeOutcome.Unavailable);

	/// <inheritdoc/>
	public virtual Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason reason,
		CancellationToken cancellationToken = default
	) =>
		Task.FromResult<WorkspaceEdit?>(null);

	/// <inheritdoc/>
	public virtual Task<WorkspaceEdit?> WillRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	) =>
		Task.FromResult<WorkspaceEdit?>(null);

	/// <inheritdoc/>
	public virtual Task DidRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	) =>
		Task.CompletedTask;

	/// <inheritdoc/>
	public virtual void Dispose() => GC.SuppressFinalize(this);

	/// <inheritdoc/>
	public virtual ValueTask DisposeAsync()
	{
		Dispose();
		GC.SuppressFinalize(this);

		return ValueTask.CompletedTask;
	}
}
