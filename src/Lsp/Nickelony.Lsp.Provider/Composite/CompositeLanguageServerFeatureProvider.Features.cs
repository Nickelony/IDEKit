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
		ILanguageServerLifecycleTarget
{
	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// Every member that implements <see cref="ILanguageServerLifecycleTarget"/> restarts at once, and a member that does
	/// not is left alone. The result is <see langword="true"/> when at least one member took the call and every member that
	/// took it is ready afterwards, and <see langword="false"/> for a composite without such a member.
	/// </para>
	/// <para>
	/// A member that throws counts as not ready, and a disposed composite returns <see langword="false"/>. A canceled
	/// token of the caller makes the call throw once a member observes it.
	/// </para>
	/// </remarks>
	public async Task<bool> RestartServerAsync(CancellationToken cancellationToken = default)
	{
		List<bool?> answers = await _set.CollectAsync<bool?>(
				documentUri: null,
				offers: null,
				askAsync: member => RestartMemberAsync(member, cancellationToken),
				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		bool[] taken = [.. answers.OfType<bool>()];
		return taken.Length > 0 && taken.All(static ready => ready);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every member that implements <see cref="ILanguageServerLifecycleTarget"/> is told the level at once, and a member that
	/// does not is left alone. A member that throws is logged, and the other members are told anyway. A disposed composite
	/// ignores the call.
	/// </remarks>
	public async Task SetTraceAsync(ServerTraceMode level, CancellationToken cancellationToken = default)
	{
		if (!Enum.IsDefined(level))
			throw new ArgumentOutOfRangeException(nameof(level), level, "The trace level must be a defined value.");

		await _set.CollectAsync<bool>(
				documentUri: null,
				offers: null,
				askAsync: member => SetMemberTraceAsync(member, level, cancellationToken),
				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static async Task<bool?> RestartMemberAsync(ILanguageServerFeatureProvider member, CancellationToken cancellationToken)
	{
		if (member is not ILanguageServerLifecycleTarget target)
			return null;

		return await target.RestartServerAsync(cancellationToken).ConfigureAwait(false);
	}

	private static async Task<bool> SetMemberTraceAsync(ILanguageServerFeatureProvider member, ServerTraceMode level, CancellationToken cancellationToken)
	{
		if (member is not ILanguageServerLifecycleTarget target)
			return false;

		await target.SetTraceAsync(level, cancellationToken).ConfigureAwait(false);
		return true;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The items of the members in member order. A request that a typed character caused goes only to the members
	/// that list the character. An item resolves through its own server, and its command runs through it too.
	/// </remarks>
	public async Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		char? typed = request.Context.TriggerCharacter;

		IReadOnlyList<(ILanguageServerFeatureProvider Member, CompletionItem Item)> offered = await _set.CollectListAsync<(
			ILanguageServerFeatureProvider,
			CompletionItem
		)>(
				documentUri: request.DocumentUri,
				offers: capabilities =>
					capabilities.SupportsCompletion
					&& (typed is not { } character || TriggerCharacterConversion.Lists(capabilities.CompletionTriggerCharacters, character)),

				askAsync: async member =>
					[.. (await member.GetCompletionItemsAsync(request, cancellationToken).ConfigureAwait(false)).Select(item => (member, item))],

				distinct: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		foreach ((ILanguageServerFeatureProvider member, CompletionItem item) in offered)
		{
			if (item.Command is { } command)
				_owners.Own(command, member);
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
				askAsync: member => member.GetHoverAsync(request, cancellationToken),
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
			askAsync: member => member.GetDefinitionAsync(request, cancellationToken),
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
			askAsync: member => member.GetTypeDefinitionAsync(request, cancellationToken),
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
			askAsync: member => member.GetDeclarationAsync(request, cancellationToken),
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
			askAsync: member => member.GetImplementationsAsync(request, cancellationToken),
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

		char? typed = request.Context?.TriggerCharacter;

		return _set.FirstAsync(
			documentUri: request.DocumentUri,

			offers: capabilities =>
				capabilities.SupportsSignatureHelp
				&& (
					typed is not { } character
					|| TriggerCharacterConversion.Lists(capabilities.SignatureHelpTriggerCharacters, character)
					|| TriggerCharacterConversion.Lists(capabilities.SignatureHelpRetriggerCharacters, character)
				),

			askAsync: member => member.GetSignatureHelpAsync(request, cancellationToken),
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

				askAsync: async member =>
					[.. (await member.GetCodeActionsAsync(request, cancellationToken).ConfigureAwait(false)).Select(action => (member, action))],

				distinct: false,
				cancellationToken
			)
			.ConfigureAwait(false);

		foreach ((ILanguageServerFeatureProvider member, CodeAction action) in offered)
			_owners.Own(action, member);

		return [.. offered.Select(static offer => offer.Action)];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The outlines of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(
		DocumentSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<DocumentSymbol>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentSymbols,
				askAsync: member => member.GetDocumentSymbolsAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The symbols of every member that lists the feature, in member order. The query names no document, so a member
	/// answers whatever documents it serves. A symbol resolves through the member that listed it.
	/// </remarks>
	public async Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		return await CollectOwnedAsync<WorkspaceSymbol>(
					documentUri: null,
					offers: static capabilities => capabilities.SupportsWorkspaceSymbols,
					askAsync: async member => await member.GetWorkspaceSymbolsAsync(request, cancellationToken).ConfigureAwait(false),
					cancellationToken
				)
				.ConfigureAwait(false)
			?? [];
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
			askAsync: member => member.GetReferencesAsync(request, cancellationToken),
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
			offers: static capabilities => capabilities.SupportsDocumentHighlights,
			askAsync: member => member.GetDocumentHighlightsAsync(request, cancellationToken),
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
			offers: static capabilities => capabilities.SupportsSelectionRanges,
			askAsync: member => member.GetSelectionRangesAsync(request, cancellationToken),
			isAnswer: static answer => answer.Count > 0,
			fallback: [],
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The links of the members that answered, in member order, with a link that two members answer for the same range
	/// and target listed once; <see langword="null"/> when no member answered. A link without a target resolves
	/// through the member that listed it, so two such links of one range stay.
	/// </remarks>
	public async Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		IReadOnlyList<DocumentLink>? links = await CollectOwnedAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentLinks,
				askAsync: member => member.GetDocumentLinksAsync(request, cancellationToken),
				cancellationToken
			)
			.ConfigureAwait(false);

		return links is null ? null : WithoutRepeatedLinks(links);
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
				askAsync: member => member.GetFoldingRangesAsync(request, cancellationToken),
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
				askAsync: member => member.PrepareRenameAsync(request, cancellationToken),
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
	/// would apply twice. Without an edit, the first <see cref="RenameOutcome.Rejected"/> answer, so the explanation
	/// of a member that rejected the rename reaches the host, and otherwise the first answer that is not
	/// <see cref="RenameOutcome.Unsupported"/>.
	/// </remarks>
	public async Task<RenameResult> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		RenameResult? rejected = null;
		RenameResult? declined = null;

		RenameResult answer = await _set.FirstAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsRename,

				askAsync: async member =>
				{
					RenameResult memberAnswer = await member.GetRenameEditsAsync(request, cancellationToken).ConfigureAwait(false);

					if (memberAnswer.Outcome == RenameOutcome.Rejected)
						rejected ??= memberAnswer;
					else if (memberAnswer.Outcome != RenameOutcome.Unsupported)
						declined ??= memberAnswer;

					return memberAnswer;
				},

				isAnswer: static answer => answer.Outcome is RenameOutcome.Edited or RenameOutcome.Canceled,
				fallback: RenameResult.Unsupported(),
				cancellationToken
			)
			.ConfigureAwait(false);

		return answer.Outcome is RenameOutcome.Edited or RenameOutcome.Canceled ? answer : rejected ?? declined ?? answer;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of the first member that has some, because the edits of two formatters of one document
	/// would apply twice. When no member has an edit, an empty list if a member said the document needs no change.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return FirstEditsAsync(
			request.DocumentUri,
			offers: static capabilities => capabilities.SupportsFormatting,
			askAsync: member => member.GetFormattingEditsAsync(request, cancellationToken),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of the first member that has some, as <see cref="GetFormattingEditsAsync"/> answers them.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return FirstEditsAsync(
			request.DocumentUri,
			offers: static capabilities => capabilities.SupportsRangeFormatting,
			askAsync: member => member.GetRangeFormattingEditsAsync(request, cancellationToken),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of the first member that lists the typed character and has some, as <see cref="GetFormattingEditsAsync"/>
	/// answers them.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return FirstEditsAsync(
			request.DocumentUri,

			offers: capabilities =>
				capabilities.SupportsOnTypeFormatting
				&& TriggerCharacterConversion.Lists(capabilities.OnTypeFormattingTriggerCharacters, request.TriggerCharacter),

			askAsync: member => member.GetOnTypeFormattingEditsAsync(request, cancellationToken),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	IReadOnlyList<char> ICompletionTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(CapabilitiesMerger.Join(HeldCapabilities(), static c => c.CompletionTriggerCharacters));

	/// <inheritdoc/>
	IReadOnlyList<char> ISignatureHelpTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(CapabilitiesMerger.Join(HeldCapabilities(), static c => c.SignatureHelpTriggerCharacters));

	/// <inheritdoc/>
	IReadOnlyList<char> ISignatureHelpTriggerCharacters.RetriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(CapabilitiesMerger.Join(HeldCapabilities(), static c => c.SignatureHelpRetriggerCharacters));

	/// <inheritdoc/>
	IReadOnlyList<char> IOnTypeFormattingTriggerCharacters.TriggerCharacters =>
		TriggerCharacterConversion.ToCharacters(CapabilitiesMerger.Join(HeldCapabilities(), static c => c.OnTypeFormattingTriggerCharacters));

	/// <inheritdoc/>
	/// <remarks>
	/// The members that serve the document are told of it, and the others never learn of it.
	/// </remarks>
	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			Notify(member, nameof(OpenDocument), () => member.OpenDocument(documentUri, documentText, documentVersion));
	}

	/// <inheritdoc/>
	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			Notify(member, nameof(UpdateDocument), () => member.UpdateDocument(documentUri, documentText, documentVersion));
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

		_owners.ForgetDocument(oldDocumentUri);

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			bool servesOld = _set.Serves(member, oldDocumentUri);
			bool servesNew = _set.Serves(member, newDocumentUri);

			if (servesOld && servesNew)
				Notify(member, nameof(RenameDocument), () => member.RenameDocument(oldDocumentUri, newDocumentUri, documentText, documentVersion));
			else if (servesOld)
				Notify(member, nameof(CloseDocument), () => member.CloseDocument(oldDocumentUri));
			else if (servesNew)
				Notify(member, nameof(OpenDocument), () => member.OpenDocument(newDocumentUri, documentText, documentVersion));
		}
	}

	/// <inheritdoc/>
	public void CloseDocument(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		_owners.ForgetDocument(documentUri);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			Notify(member, nameof(CloseDocument), () => member.CloseDocument(documentUri));
	}

	/// <inheritdoc/>
	public void MarkDocumentSaved(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
			Notify(member, nameof(MarkDocumentSaved), () => member.MarkDocumentSaved(documentUri));
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every member is told, and the outcomes combine as the first of these that a member reported: the change applied,
	/// the token was canceled, the member held the folder already or held no such folder to remove, or no member could
	/// take it. A member that throws the cancellation of the caller counts as canceled, and a member that fails otherwise
	/// counts as unavailable. A token that is canceled before the call ends it as canceled, whatever the members are.
	/// A path that is blank or relative throws before any member is asked, and so before the token counts. A path that
	/// the client of a member cannot normalize fails that member, which counts as unavailable.
	/// </remarks>
	public async Task<WorkspaceFolderChangeOutcome> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default)
	{
		WorkspaceFolderPathValidation.Validate(folderPath);

		if (cancellationToken.IsCancellationRequested)
			return WorkspaceFolderChangeOutcome.Canceled;

		List<WorkspaceFolderChangeOutcome> answers = await _set.CollectAsync(
				documentUri: null,
				offers: null,
				askAsync: member => ReportCancellationAsync(() => member.AddWorkspaceFolderAsync(folderPath, cancellationToken), cancellationToken),
				fallback: WorkspaceFolderChangeOutcome.Unavailable,
				cancellationToken
			)
			.ConfigureAwait(false);

		return CombineFolderChanges(answers);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every member is told, and the outcomes combine as the first of these that a member reported: the change applied,
	/// the token was canceled, the member held the folder already or held no such folder to remove, or no member could
	/// take it. A member that throws the cancellation of the caller counts as canceled, and a member that fails otherwise
	/// counts as unavailable. A token that is canceled before the call ends it as canceled, whatever the members are.
	/// A path that is blank or relative throws before any member is asked, and so before the token counts. A path that
	/// the client of a member cannot normalize fails that member, which counts as unavailable.
	/// </remarks>
	public async Task<WorkspaceFolderChangeOutcome> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken = default)
	{
		WorkspaceFolderPathValidation.Validate(folderPath);

		if (cancellationToken.IsCancellationRequested)
			return WorkspaceFolderChangeOutcome.Canceled;

		List<WorkspaceFolderChangeOutcome> answers = await _set.CollectAsync(
				documentUri: null,
				offers: null,
				askAsync: member => ReportCancellationAsync(() => member.RemoveWorkspaceFolderAsync(folderPath, cancellationToken), cancellationToken),
				fallback: WorkspaceFolderChangeOutcome.Unavailable,
				cancellationToken
			)
			.ConfigureAwait(false);

		return CombineFolderChanges(answers);
	}

	/// <summary>
	/// Awaits the change of one member and reports the cancellation of the caller as an outcome, so the other members
	/// still decide the result.
	/// </summary>
	/// <param name="change">Starts the change of the member, which may throw before it returns a task.</param>
	/// <param name="cancellationToken">The token of the caller.</param>
	/// <returns>The outcome of the member, or <see cref="WorkspaceFolderChangeOutcome.Canceled"/> for the token of the caller.</returns>
	private static async Task<WorkspaceFolderChangeOutcome> ReportCancellationAsync(
		Func<Task<WorkspaceFolderChangeOutcome>> change,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await change().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return WorkspaceFolderChangeOutcome.Canceled;
		}
	}

	/// <summary>Combines the outcomes that the members reported for one change of the workspace folders.</summary>
	/// <param name="answers">The outcomes of the members, one for each.</param>
	/// <returns>
	/// <see cref="WorkspaceFolderChangeOutcome.Applied"/> when a member applied the change, because a member that took
	/// the folder tells its server whatever the others did; otherwise <see cref="WorkspaceFolderChangeOutcome.Canceled"/>
	/// when a member saw the canceled token; otherwise <see cref="WorkspaceFolderChangeOutcome.Unchanged"/> when a member
	/// held the folder already or held no such folder; otherwise <see cref="WorkspaceFolderChangeOutcome.Unavailable"/>,
	/// which is also the outcome of a composite without a member and of a member that failed.
	/// </returns>
	private static WorkspaceFolderChangeOutcome CombineFolderChanges(IReadOnlyList<WorkspaceFolderChangeOutcome> answers)
	{
		if (answers.Contains(WorkspaceFolderChangeOutcome.Applied))
			return WorkspaceFolderChangeOutcome.Applied;

		if (answers.Contains(WorkspaceFolderChangeOutcome.Canceled))
			return WorkspaceFolderChangeOutcome.Canceled;

		return answers.Contains(WorkspaceFolderChangeOutcome.Unchanged) ? WorkspaceFolderChangeOutcome.Unchanged : WorkspaceFolderChangeOutcome.Unavailable;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The edits of the members that serve the document, as one edit that lists them in member order.
	/// </remarks>
	public async Task<WorkspaceEdit?> WillSaveDocumentAsync(
		DocumentUri documentUri,
		string documentText,
		DocumentSaveReason reason,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		List<WorkspaceEdit?> edits = await _set.CollectAsync(
				documentUri,
				offers: null,
				askAsync: member => member.WillSaveDocumentAsync(documentUri, documentText, reason, cancellationToken),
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
				askAsync: member => member.WillRunFileOperationAsync(kind, files, cancellationToken),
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

				askAsync: async member =>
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
	public async Task<IReadOnlyList<WorkspaceSymbol>> StreamWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbol>> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		var forwarder = new BatchForwarder(progress);

		// A batch reaches the host before the member answers, so the member owns its symbols from the batch on.
		return await CollectOwnedAsync<WorkspaceSymbol>(
					documentUri: null,
					offers: static capabilities => capabilities.SupportsWorkspaceSymbols,

					askAsync: async member =>
						await member
							.StreamWorkspaceSymbolsAsync(request, new OwningProgress(forwarder, _owners, member), cancellationToken)
							.ConfigureAwait(false),

					cancellationToken
				)
				.ConfigureAwait(false)
			?? [];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The composite is loading while a member is, and holds no load after disposal.
	/// </remarks>
	bool IWorkspaceSymbolReadiness.IsLoading => !_set.IsClosed && _set.Members.Any(static member => member.IsLoading);

	/// <inheritdoc/>
	/// <remarks>
	/// The wait ends when every member has finished loading. A member that throws counts as loaded.
	/// </remarks>
	async Task IWorkspaceSymbolReadiness.WaitUntilLoadedAsync(CancellationToken cancellationToken)
	{
		await _set.CollectAsync(
				documentUri: null,
				offers: null,

				askAsync: async member =>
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
	/// A hint resolves through the member that listed it.
	/// </remarks>
	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return CollectOwnedAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsInlayHints,
			askAsync: member => member.GetInlayHintsAsync(request, cancellationToken),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The suggestions of the members that answered, in member order, with a suggestion that two members answer
	/// for the same text and range listed once; <see langword="null"/> when no member answered.
	/// </remarks>
	public async Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		List<IReadOnlyList<InlineCompletionItem>?> answers = await _set.CollectAsync(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsInlineCompletions,
				askAsync: member => member.GetInlineCompletionsAsync(request, cancellationToken),
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return JoinAnswered(answers, distinct: false) is { } suggestions ? WithoutRepeatedSuggestions(suggestions) : null;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The lenses of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// A lens resolves through the member that listed it.
	/// </remarks>
	public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return CollectOwnedAsync(
			documentUri: request.DocumentUri,
			offers: static capabilities => capabilities.SupportsCodeLenses,
			askAsync: member => member.GetCodeLensesAsync(request, cancellationToken),
			cancellationToken
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The colors of the members that answered, in member order; <see langword="null"/> when no member answered.
	/// The composite remembers which member listed the color of each range, so the presentations of that range come
	/// from the same member.
	/// </remarks>
	public async Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(
		DocumentColorRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);

		CompositeOwnerTable.ColorRequest colorRequest = _owners.BeginColorRequest(request.DocumentUri);

		Dictionary<TextRange, ILanguageServerFeatureProvider>? owners = null;

		try
		{
			List<(ILanguageServerFeatureProvider? Member, IReadOnlyList<DocumentColor>? Colors)> answers = await _set.CollectAsync<(
				ILanguageServerFeatureProvider?,
				IReadOnlyList<DocumentColor>?
			)>(
					documentUri: request.DocumentUri,
					offers: static capabilities => capabilities.SupportsDocumentColors,
					askAsync: async member => (member, await member.GetDocumentColorsAsync(request, cancellationToken).ConfigureAwait(false)),
					fallback: (null, null),
					cancellationToken
				)
				.ConfigureAwait(false);

			owners = [];

			foreach ((ILanguageServerFeatureProvider? member, IReadOnlyList<DocumentColor>? colors) in answers)
			{
				if (member is null)
					continue;

				foreach (DocumentColor color in colors ?? [])
					owners.TryAdd(color.Range, member);
			}

			return JoinAnswered([.. answers.Select(static answer => answer.Colors)], distinct: false);
		}
		finally
		{
			// The table stores the owners unless the document closed or was renamed, or the composite was disposed, while the request ran.
			_owners.CompleteColorRequest(colorRequest, owners);
		}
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

		if (_owners.TryGetColorOwner(request.DocumentUri, request.Range, out ILanguageServerFeatureProvider? owner))
		{
			return await _set.AskAsync(
					member: owner,
					askAsync: member => member.GetColorPresentationsAsync(request, cancellationToken),
					fallback: [],
					cancellationToken
				)
				.ConfigureAwait(false);
		}

		return await _set.FirstAsync<IReadOnlyList<ColorPresentation>>(
				documentUri: request.DocumentUri,
				offers: static capabilities => capabilities.SupportsDocumentColors,
				askAsync: member => member.GetColorPresentationsAsync(request, cancellationToken),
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
			askAsync: member => member.GetLinkedEditingRangesAsync(request, cancellationToken),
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
				askAsync: member => member.GetInlineValuesAsync(request, cancellationToken),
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
			askAsync: async member => Own(await member.PrepareCallHierarchyAsync(request, cancellationToken).ConfigureAwait(false), member),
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
			askAsync: member => member.GetIncomingCallsAsync(item, cancellationToken),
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
			askAsync: member => member.GetOutgoingCallsAsync(item, cancellationToken),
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
			askAsync: async member => Own(await member.PrepareTypeHierarchyAsync(request, cancellationToken).ConfigureAwait(false), member),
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
			askAsync: member => member.GetSupertypesAsync(item, cancellationToken),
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
			askAsync: member => member.GetSubtypesAsync(item, cancellationToken),
			itemOf: static other => other,
			cancellationToken
		);
	}

	// The edits of the first member that has some. A member that answers an empty list says that the document needs no change, which
	// stands when no member has an edit, and a member that answers null has no answer.
	private async Task<IReadOnlyList<TextEdit>?> FirstEditsAsync(
		DocumentUri documentUri,
		Func<LanguageServerFeatureProviderCapabilities, bool> offers,
		Func<ILanguageServerFeatureProvider, Task<IReadOnlyList<TextEdit>?>> askAsync,
		CancellationToken cancellationToken
	)
	{
		IReadOnlyList<TextEdit>? noChange = null;

		IReadOnlyList<TextEdit>? edits = await _set.FirstAsync(
				documentUri,
				offers,

				askAsync: async member =>
				{
					IReadOnlyList<TextEdit>? answer = await askAsync(member).ConfigureAwait(false);

					if (answer is { Count: 0 })
						noChange ??= answer;

					return answer;
				},

				isAnswer: static answer => answer is { Count: > 0 },
				fallback: null,
				cancellationToken
			)
			.ConfigureAwait(false);

		return edits ?? noChange;
	}

	// The lists of the members that answered joined in member order, with an entry that two members answer listed once
	// when distinct is set, or null when no member answered.
	private static IReadOnlyList<TItem>? JoinAnswered<TItem>(List<IReadOnlyList<TItem>?> answers, bool distinct)
	{
		if (answers.All(static answer => answer is null))
			return null;

		IEnumerable<TItem> joined = answers.SelectMany(static answer => answer ?? []);

		return [.. distinct ? joined.Distinct() : joined];
	}

	// A link that two members answer for the same range and target listed once. A link without a target resolves through its
	// member, so it stays even when another member answers the same range.
	private static List<DocumentLink> WithoutRepeatedLinks(IReadOnlyList<DocumentLink> links)
	{
		var seen = new HashSet<(TextRange Range, DocumentUri Target)>();
		var kept = new List<DocumentLink>(links.Count);

		foreach (DocumentLink link in links)
		{
			if (link.Target is not { } target || seen.Add((link.Range, target)))
				kept.Add(link);
		}

		return kept;
	}

	// A suggestion that two members answer with the same text and range listed once, as the editors that merge inline
	// completions drop a repeated suggestion.
	private static List<InlineCompletionItem> WithoutRepeatedSuggestions(IReadOnlyList<InlineCompletionItem> suggestions)
	{
		var seen = new HashSet<(string InsertText, TextRange? Range, bool IsSnippet)>();
		var kept = new List<InlineCompletionItem>(suggestions.Count);

		foreach (InlineCompletionItem suggestion in suggestions)
		{
			if (seen.Add((suggestion.InsertText, suggestion.Range, suggestion.IsSnippet)))
				kept.Add(suggestion);
		}

		return kept;
	}

	// Tells one member of a document call. A member that throws is logged and the later members are told anyway, as a member
	// that throws in a request counts as its fallback.
	private void Notify(ILanguageServerFeatureProvider member, string call, Action notify)
	{
		try
		{
			notify();
		}
		catch (Exception exception)
		{
			_set.LogNotificationFailure(call, member, exception);
		}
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
