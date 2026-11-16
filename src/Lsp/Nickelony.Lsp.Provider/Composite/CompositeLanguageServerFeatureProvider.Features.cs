using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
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
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

public sealed partial class CompositeLanguageServerFeatureProvider
	: ICompletionTriggerCharacters,
		ISignatureHelpTriggerCharacters,
		IOnTypeFormattingTriggerCharacters,
		ICodeActionResolver,
		ICodeActionCommandRunner
{
	/// <inheritdoc/>
	/// <remarks>
	/// The items of the members in member order. A request that a typed character caused goes only to the members
	/// that list the character. An item resolves through its own server, and its command runs through it too.
	/// </remarks>
	public async Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string? typed = request.Context.TriggerCharacter?.ToString();

		IReadOnlyList<(ILanguageServerFeatureProvider Member, CompletionItem Item)> offered = await _set.CollectListAsync<(
			ILanguageServerFeatureProvider,
			CompletionItem
		)>(
				documentUri: request.DocumentUri,
				offers: capabilities => capabilities.SupportsCompletion && (typed is null || Lists(capabilities.CompletionTriggerCharacters, typed)),

				ask: async member =>
					[.. (await member.GetCompletionItemsAsync(request, cancellationToken).ConfigureAwait(false)).Select(item => (member, item))],

				distinct: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		foreach ((ILanguageServerFeatureProvider member, CompletionItem item) in offered)
		{
			if (item.Command is { } command)
				_owners.AddOrUpdate(command, member);
		}

		return [.. offered.Select(static offer => offer.Item)];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The contents of the members that answered, joined, with the symbol and the range of the first.
	/// </remarks>
	public async Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<HoverInformation?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsHover,
				ask: member => member.GetHoverAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return AnswerMerger.MergeHovers([.. answers.OfType<HoverInformation>()]);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The location of the first member that has one.
	/// </remarks>
	public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsDefinition,
			ask: member => member.GetDefinitionAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsTypeDefinition,
			ask: member => member.GetTypeDefinitionAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsDeclaration,
			ask: member => member.GetDeclarationAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The locations of the members, in member order, with a location that two members answer listed once.
	/// </remarks>
	public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.CollectListAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsImplementation,
			ask: member => member.GetImplementationsAsync(request, cancellationToken),
			distinct: true,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The help of the first member that has some. A request that a typed character caused goes only to the members
	/// that list the character as a trigger or a retrigger.
	/// </remarks>
	public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string? typed = request.Context?.TriggerCharacter;

		return _set.FirstAsync(
			documentUri: request.DocumentUri,

			offers: capabilities =>
				capabilities.SupportsSignatureHelp
				&& (
					typed is null
					|| Lists(capabilities.SignatureHelpTriggerCharacters, typed)
					|| Lists(capabilities.SignatureHelpRetriggerCharacters, typed)
				),

			ask: member => member.GetSignatureHelpAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The actions of the members, in member order. An action resolves and runs its command through the member
	/// that offered it.
	/// </remarks>
	public async Task<IReadOnlyList<CodeAction>> GetCodeActionsAsync(CodeActionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<(ILanguageServerFeatureProvider Member, CodeAction Action)> offered = await _set.CollectListAsync<(
			ILanguageServerFeatureProvider,
			CodeAction
		)>(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsCodeActions,

				ask: async member =>
					[.. (await member.GetCodeActionsAsync(request, cancellationToken).ConfigureAwait(false)).Select(action => (member, action))],

				distinct: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		foreach ((ILanguageServerFeatureProvider member, CodeAction action) in offered)
			Own(action, member);

		return [.. offered.Select(static offer => offer.Action)];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The resolve goes to the member that offered the action. An action no member offered goes to the members in order
	/// until one resolves it, and comes back unchanged when none does.
	/// </remarks>
	async Task<CodeAction> ICodeActionResolver.ResolveAsync(CodeAction action, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(action);

		if (_owners.TryGetValue(action, out ILanguageServerFeatureProvider? owner))
			return await ResolveThroughAsync(owner, action, cancellationToken).ConfigureAwait(false);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri: null, offers: null))
		{
			CodeAction resolved = await ResolveThroughAsync(member, action, cancellationToken).ConfigureAwait(false);

			if (!ReferenceEquals(resolved, action))
				return resolved;
		}

		return action;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that offered the command runs it. A command no member offered goes to the members in order
	/// until one runs it.
	/// </remarks>
	async Task<bool> ICodeActionCommandRunner.TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(command);

		if (_owners.TryGetValue(command, out ILanguageServerFeatureProvider? owner))
			return await RunThroughAsync(owner, command, cancellationToken).ConfigureAwait(false);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri: null, offers: null))
		{
			if (await RunThroughAsync(member, command, cancellationToken).ConfigureAwait(false))
				return true;
		}

		return false;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The outlines of the members, in member order.
	/// </remarks>
	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.CollectListAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsDocumentSymbols,
			ask: member => member.GetDocumentSymbolsAsync(request, cancellationToken),
			distinct: false,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The symbols of every member that lists the feature, in member order. The query names no document, so a member
	/// answers whatever documents it serves.
	/// </remarks>
	public Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.CollectListAsync(
			documentUri: null,
			offers: static capabilities => capabilities.SupportsWorkspaceSymbols,
			ask: member => member.GetWorkspaceSymbolsAsync(request, cancellationToken),
			distinct: false,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The locations of the members, in member order, with a location that two members answer listed once.
	/// </remarks>
	public Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.CollectListAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsReferences,
			ask: member => member.GetReferencesAsync(request, cancellationToken),
			distinct: true,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The highlights of the members, in member order, with a highlight that two members answer listed once.
	/// </remarks>
	public Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.CollectListAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsDocumentHighlight,
			ask: member => member.GetDocumentHighlightsAsync(request, cancellationToken),
			distinct: true,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The ranges of the first member that has some, because the ranges of one answer nest.
	/// </remarks>
	public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync<IReadOnlyList<TextRange>>(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsSelectionRange,
			ask: member => member.GetSelectionRangesAsync(request, cancellationToken),
			isAnswer: static answer => answer.Count > 0,
			fallback: [],
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The links of the members that answered, in member order, with a link that two members
	/// answer listed once; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<DocumentLink>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentLinks,
				ask: member => member.GetDocumentLinksAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: true);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The ranges of the members that answered, in member order, with a range that two members
	/// answer listed once; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<FoldingRange>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsFoldingRanges,
				ask: member => member.GetFoldingRangesAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: true);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The first member that finds the name renameable answers; otherwise, the first answer
	/// that is not <see cref="RenamePreparationOutcome.Unsupported"/>.
	/// </remarks>
	public async Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<RenamePreparationResult> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsPrepareRename || capabilities.SupportsRename,
				ask: member => member.PrepareRenameAsync(request, cancellationToken),
				fallback: RenamePreparationResult.Unsupported(),
				cancellationToken
			)
			.ConfigureAwait(false);

		return answers.FirstOrDefault(static answer => answer.Outcome == RenamePreparationOutcome.Renameable)
			?? answers.FirstOrDefault(static answer => answer.Outcome != RenamePreparationOutcome.Unsupported)
			?? RenamePreparationResult.Unsupported();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edit of the first member that has one, because the edits of two members that rename one name
	/// would apply twice.
	/// </remarks>
	public Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsRename,
			ask: member => member.GetRenameEditsAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edit of the first member that has one, because the edits of two formatters of one document
	/// would apply twice.
	/// </remarks>
	public Task<WorkspaceEdit?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsFormatting,
			ask: member => member.GetFormattingEditsAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	public Task<WorkspaceEdit?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsRangeFormatting,
			ask: member => member.GetRangeFormattingEditsAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edit of the first member that lists the typed character and has one.
	/// </remarks>
	public Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,

			offers: capabilities =>
				capabilities.SupportsOnTypeFormatting && Lists(capabilities.OnTypeFormattingTriggerCharacters, request.TriggerCharacter),

			ask: member => member.GetOnTypeFormattingEditsAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	IReadOnlyList<string> ICompletionTriggerCharacters.TriggerCharacters =>
		CapabilitiesMerger.Join(HeldCapabilities(), static c => c.CompletionTriggerCharacters);

	/// <inheritdoc/>
	IReadOnlyList<string> ISignatureHelpTriggerCharacters.TriggerCharacters =>
		CapabilitiesMerger.Join(HeldCapabilities(), static c => c.SignatureHelpTriggerCharacters);

	/// <inheritdoc/>
	IReadOnlyList<string> ISignatureHelpTriggerCharacters.RetriggerCharacters =>
		CapabilitiesMerger.Join(HeldCapabilities(), static c => c.SignatureHelpRetriggerCharacters);

	/// <inheritdoc/>
	IReadOnlyList<string> IOnTypeFormattingTriggerCharacters.TriggerCharacters =>
		CapabilitiesMerger.Join(HeldCapabilities(), static c => c.OnTypeFormattingTriggerCharacters);

	/// <inheritdoc/>
	/// <remarks>
	/// The members that serve the document are told of it, and the others never learn of it.
	/// </remarks>
	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			member.OpenDocument(documentUri, documentText, documentVersion);
	}

	/// <inheritdoc/>
	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			member.UpdateDocument(documentUri, documentText, documentVersion);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A member that serves both names takes the rename. A member that served the old name only closes the document,
	/// and one that serves the new name only opens it, so a rename that moves a document from one server
	/// to another follows it.
	/// </remarks>
	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		if (_set.IsClosed)
			return;

		_ = _colorOwners.TryRemove(oldDocumentUri, out _);

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			bool servesOld = _set.Serves(member, oldDocumentUri);
			bool servesNew = _set.Serves(member, newDocumentUri);

			if (servesOld && servesNew)
				member.RenameDocument(oldDocumentUri, newDocumentUri, documentText, documentVersion);
			else if (servesOld)
				member.CloseDocument(oldDocumentUri);
			else if (servesNew)
				member.OpenDocument(newDocumentUri, documentText, documentVersion);
		}
	}

	/// <inheritdoc/>
	public void CloseDocument(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		_ = _colorOwners.TryRemove(documentUri, out _);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			member.CloseDocument(documentUri);
	}

	/// <inheritdoc/>
	public void SaveDocument(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			member.SaveDocument(documentUri);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every member is told, and the result is <see langword="true"/> when a member took the folder.
	/// </remarks>
	public async Task<bool> AddWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(directoryPath);

		List<bool> answers = await _set.CollectAsync(
				documentUri: null,
				offers: null,
				ask: member => member.AddWorkspaceFolderAsync(directoryPath, cancellationToken),
				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		return answers.Contains(true);
	}

	/// <inheritdoc/>
	public async Task<bool> RemoveWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(directoryPath);

		List<bool> answers = await _set.CollectAsync(
				documentUri: null,
				offers: null,
				ask: member => member.RemoveWorkspaceFolderAsync(directoryPath, cancellationToken),
				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		return answers.Contains(true);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of the members that serve the document, as one edit that lists them in member order.
	/// </remarks>
	public async Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveKind kind,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		List<WorkspaceEdit?> edits = await _set.CollectAsync(
				documentUri,
				offers: null,
				ask: member => member.WillSaveDocumentAsync(documentUri, documentText, kind, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return AnswerMerger.MergeEdits(edits);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of every member, as one edit that lists them in member order.
	/// </remarks>
	public async Task<WorkspaceEdit?> WillRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(files);

		List<WorkspaceEdit?> edits = await _set.CollectAsync(
				documentUri: null,
				offers: null,
				ask: member => member.WillRunFileOperationAsync(kind, files, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return AnswerMerger.MergeEdits(edits);
	}

	/// <inheritdoc/>
	public async Task DidRunFileOperationAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(files);

		await _set.CollectAsync(
				documentUri: null,
				offers: null,

				ask: async member =>
				{
					await member.DidRunFileOperationAsync(kind, files, cancellationToken).ConfigureAwait(false);
					return true;
				},

				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The symbols of every member that lists the feature, in member order. The batches of the members reach
	/// <paramref name="progress"/> one at a time, in the order they arrive.
	/// </remarks>
	public Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		var forwarder = new BatchForwarder(progress);

		return _set.CollectListAsync(
			documentUri: null,
			offers: static capabilities => capabilities.SupportsWorkspaceSymbols,
			ask: member => member.StreamWorkspaceSymbolsAsync(request, forwarder, cancellationToken),
			distinct: false,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The composite is loading while a member is, and holds no load after disposal.
	/// </remarks>
	public bool IsLoading => !_set.IsClosed && _set.Members.Any(static member => member.IsLoading);

	/// <inheritdoc/>
	/// <remarks>
	/// The wait ends when every member has finished loading. A member that throws counts as loaded.
	/// </remarks>
	public async Task WaitUntilLoadedAsync(CancellationToken cancellationToken = default)
	{
		await _set.CollectAsync(
				documentUri: null,
				offers: null,

				ask: async member =>
				{
					await member.WaitUntilLoadedAsync(cancellationToken).ConfigureAwait(false);
					return true;
				},

				fallback: true,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The hints of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<InlayHint>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsInlayHints,
				ask: member => member.GetInlayHintsAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The suggestions of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<InlineCompletionItem>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsInlineCompletion,
				ask: member => member.GetInlineCompletionsAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The lenses of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<CodeLens>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsCodeLenses,
				ask: member => member.GetCodeLensesAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The colors of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// The composite remembers which member listed the color of each range, so the presentations of that range come
	/// from the same member.
	/// </remarks>
	public async Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<(ILanguageServerFeatureProvider? Member, IReadOnlyList<DocumentColor>? Colors)> answers = await _set.CollectAsync<(
			ILanguageServerFeatureProvider?,
			IReadOnlyList<DocumentColor>?
		)>(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentColors,
				ask: async member => (member, await member.GetDocumentColorsAsync(request, cancellationToken).ConfigureAwait(false)),
				fallback: (null, null),
				cancellationToken
			)
			.ConfigureAwait(false);

		var owners = new Dictionary<TextRange, ILanguageServerFeatureProvider>();

		foreach ((ILanguageServerFeatureProvider? member, IReadOnlyList<DocumentColor>? colors) in answers)
		{
			if (member is null)
				continue;

			foreach (DocumentColor color in colors ?? [])
				owners.TryAdd(color.Range, member);
		}

		IReadOnlyList<DocumentColor>? joined = JoinAnswered([.. answers.Select(static answer => answer.Colors)], distinct: false);

		if (_set.IsClosed)
			return joined;

		_colorOwners[request.DocumentUri] = owners;

		// A dispose that runs between the check and the write has cleared the table already, so the entry is dropped here.
		if (_set.IsClosed)
			_colorOwners.Clear();

		return joined;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that listed the color of the range answers. A range that no member listed goes to the members
	/// in order until one has a presentation.
	/// </remarks>
	public async Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (_set.IsClosed)
			return [];

		if (
			_colorOwners.TryGetValue(request.DocumentUri, out Dictionary<TextRange, ILanguageServerFeatureProvider>? owners)
			&& owners.TryGetValue(request.Range, out ILanguageServerFeatureProvider? owner)
		)
		{
			return await _set.AskAsync(
					member: owner,
					ask: member => member.GetColorPresentationsAsync(request, cancellationToken),
					fallback: [],
					cancellationToken
				)
				.ConfigureAwait(false);
		}

		return await _set.FirstAsync<IReadOnlyList<ColorPresentation>>(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentColors,
				ask: member => member.GetColorPresentationsAsync(request, cancellationToken),
				isAnswer: static answer => answer.Count > 0,
				fallback: [],
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The ranges of the first member that has some, because two members that link one name would edit it twice.
	/// </remarks>
	public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsLinkedEditing,
			ask: member => member.GetLinkedEditingRangesAsync(request, cancellationToken),
			isAnswer: static answer => answer is not null,
			fallback: null,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The values of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<InlineValue>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsInlineValues,
				ask: member => member.GetInlineValuesAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The items of the first member that has some. That member owns each item, so an expansion of it goes back to it.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync<IReadOnlyList<HierarchyItem>>(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsCallHierarchy,
			ask: async member => Own(await member.PrepareCallHierarchyAsync(request, cancellationToken).ConfigureAwait(false), member),
			isAnswer: static answer => answer.Count > 0,
			fallback: [],
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that listed the item answers.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);

		return ExpandAsync(
			item,
			offers: static capabilities => capabilities.SupportsCallHierarchy,
			ask: member => member.GetIncomingCallsAsync(item, cancellationToken),
			itemOf: static call => call.Item,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that listed the item answers.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);

		return ExpandAsync(
			item,
			offers: static capabilities => capabilities.SupportsCallHierarchy,
			ask: member => member.GetOutgoingCallsAsync(item, cancellationToken),
			itemOf: static call => call.Item,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The items of the first member that has some. That member owns each item, so an expansion of it goes back to it.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return _set.FirstAsync<IReadOnlyList<HierarchyItem>>(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsTypeHierarchy,
			ask: async member => Own(await member.PrepareTypeHierarchyAsync(request, cancellationToken).ConfigureAwait(false), member),
			isAnswer: static answer => answer.Count > 0,
			fallback: [],
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that listed the item answers.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);

		return ExpandAsync(
			item,
			offers: static capabilities => capabilities.SupportsTypeHierarchy,
			ask: member => member.GetSupertypesAsync(item, cancellationToken),
			itemOf: static other => other,
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The member that listed the item answers.
	/// </remarks>
	public Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(item);

		return ExpandAsync(
			item,
			offers: static capabilities => capabilities.SupportsTypeHierarchy,
			ask: member => member.GetSubtypesAsync(item, cancellationToken),
			itemOf: static other => other,
			cancellationToken
		);
	}

	private static bool Lists(IReadOnlyList<string> characters, string typed) => characters.Contains(typed, StringComparer.Ordinal);

	// The lists of the members that answered joined in member order, with an entry that two members answer listed once
	// when distinct is set, or null when no member answered.
	private static IReadOnlyList<TItem>? JoinAnswered<TItem>(List<IReadOnlyList<TItem>?> answers, bool distinct)
	{
		if (answers.All(static answer => answer is null))
			return null;

		IEnumerable<TItem> joined = answers.SelectMany(static answer => answer ?? []);

		return [.. distinct ? joined.Distinct() : joined];
	}

	// Remembers that a member listed each item, so that an expansion of the item goes back to it.
	private IReadOnlyList<HierarchyItem> Own(IReadOnlyList<HierarchyItem> items, ILanguageServerFeatureProvider member)
	{
		foreach (HierarchyItem item in items)
			_owners.AddOrUpdate(item, member);

		return items;
	}

	// Asks the member that listed the item, or the members that serve its document in order for an item no member listed,
	// and remembers the member that answered as the owner of the items of its answer.
	private async Task<IReadOnlyList<TAnswer>?> ExpandAsync<TAnswer>(
		HierarchyItem item,
		Func<LanguageServerFeatureProviderCapabilities, bool> offers,
		Func<ILanguageServerFeatureProvider, Task<IReadOnlyList<TAnswer>?>> ask,
		Func<TAnswer, HierarchyItem> itemOf,
		CancellationToken cancellationToken
	)
	{
		if (_set.IsClosed)
			return null;

		async Task<IReadOnlyList<TAnswer>?> AskOwningAsync(ILanguageServerFeatureProvider member)
		{
			IReadOnlyList<TAnswer>? answer = await ask(member).ConfigureAwait(false);

			foreach (TAnswer entry in answer ?? [])
				_owners.AddOrUpdate(itemOf(entry), member);

			return answer;
		}

		if (_owners.TryGetValue(item, out ILanguageServerFeatureProvider? owner))
			return await _set.AskAsync(member: owner, ask: AskOwningAsync, fallback: null, cancellationToken).ConfigureAwait(false);

		return await _set.FirstAsync(
				documentUri: item.DocumentUri,
				offers,
				ask: AskOwningAsync,
				isAnswer: static answer => answer is not null,
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private async Task<CodeAction> ResolveThroughAsync(ILanguageServerFeatureProvider member, CodeAction action, CancellationToken cancellationToken)
	{
		if (member is not ICodeActionResolver resolver)
			return action;

		CodeAction resolved = await _set.AskAsync(
				member,
				ask: _ => resolver.ResolveAsync(action, cancellationToken),
				fallback: action,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (!ReferenceEquals(resolved, action))
			Own(resolved, member);

		return resolved;
	}

	private Task<bool> RunThroughAsync(ILanguageServerFeatureProvider member, CodeActionCommand command, CancellationToken cancellationToken)
	{
		return member is ICodeActionCommandRunner runner
			? _set.AskAsync(member, ask: _ => runner.TryRunAsync(command, cancellationToken), fallback: false, cancellationToken)
			: Task.FromResult(false);
	}

	// Remembers which member offered an action, its command and its children, so that a resolve or a run goes back to it.
	private void Own(CodeAction action, ILanguageServerFeatureProvider member)
	{
		_owners.AddOrUpdate(action, member);

		if (action.Command is { } command)
			_owners.AddOrUpdate(command, member);

		foreach (CodeAction child in action.Children)
			Own(child, member);
	}

	// Reports the batches of every member to one progress one at a time, on the thread of the member that raises them.
	private sealed class BatchForwarder(IProgress<IReadOnlyList<WorkspaceSymbol>> inner) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		private readonly object _sync = new();

		public void Report(IReadOnlyList<WorkspaceSymbol> value)
		{
			lock (_sync)
				inner.Report(value);
		}
	}
}
