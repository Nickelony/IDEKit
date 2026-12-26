using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Applies a language-server <see cref="WorkspaceEdit"/> through a view coordinator, so every attached view follows
/// the change.
/// </summary>
/// <remarks>
/// An apply opens
/// the documents the store does not track, has the views of each document publish their pending edits, and then plans
/// the edit against the published text. The plan is all or nothing, but the replacements run one document at a time
/// and are not atomic, so a confirmed change stays applied when a later document is not replaced. An edit with file
/// operations applies its steps in order and stops at the first step that fails, keeping the steps before it. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsEditsGuide.md#language-server-edits">language-server edits</see>
/// section describes the steps and the result.
/// </remarks>
public sealed class WorkspaceEditApplier
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentOpenOptions? _openOptions;
	private readonly bool _checkDocumentVersions;
	private readonly DocumentReplacementApplierOptions _replacementOptions;
	private readonly bool _saveUnattachedDocuments;
	private readonly bool _closeSavedOpenedDocuments;
	private readonly WorkspaceEditApplierOptions _options;
	private readonly Func<IReadOnlyList<ChangeAnnotationGroup>, CancellationToken, Task<bool>>? _confirmAnnotatedEditAsync;

	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views follow the replacements.
	/// </param>
	/// <param name="options">
	/// The open, version and replacement choices; the default plans only the documents the store tracks and refuses
	/// an edit that addresses an older version of its document.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public WorkspaceEditApplier(IDocumentViewCoordinator coordinator, WorkspaceEditApplierOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		options ??= WorkspaceEditApplierOptions.Default;

		_options = options;
		_coordinator = coordinator;
		_openOptions = options.OpenOptions;
		_checkDocumentVersions = options.CheckDocumentVersions;
		_replacementOptions = options.ReplacementOptions;
		_saveUnattachedDocuments = options.SaveUnattachedDocuments;
		_closeSavedOpenedDocuments = options.CloseSavedOpenedDocuments;
		_confirmAnnotatedEditAsync = options.ConfirmAnnotatedEditAsync;
	}

	/// <summary>
	/// Applies the edit when every document it names can be changed as asked, and the host confirmed
	/// it when an annotation asks for that.
	/// </summary>
	/// <param name="edit">The edit a language-server provider returned.</param>
	/// <param name="cancellationToken">A token that can cancel the apply.</param>
	/// <returns>
	/// The plan, and the replacement result of the runs of text edits
	/// that were replaced; a canceled token ends the apply with a <see cref="DocumentReplacementOutcome.Canceled"/>
	/// or <see cref="DocumentReplacementOutcome.PartiallyApplied"/> replacement result.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="edit"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">
	/// The coordinator was stopped or disposed before the plan, so no document changed.
	/// </exception>
	/// <remarks>
	/// <para>
	/// An edit with a change annotation that needs
	/// confirmation goes to <see cref="WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync"/> first. A declined edit,
	/// and one that needs confirmation while the applier has no hook, change no document and no file, and the result
	/// says which in <see cref="WorkspaceEditApplyResult.Confirmation"/>.
	/// </para>
	/// <para>
	/// A canceled token never throws. A cancellation before the plan returns a plan
	/// that names no target and no issue, with a <see cref="DocumentReplacementOutcome.Canceled"/> replacement result,
	/// so no document changed. From the first replacement on, a cancellation or a stop
	/// of the coordinator ends the apply with a canceled or partial <see cref="WorkspaceEditApplyResult.Replacement"/>.
	/// A document the apply opened stays tracked with its changes unsaved, a canceled apply included,
	/// and <see cref="WorkspaceEditApplyResult.OpenedDocuments"/> names it.
	/// </para>
	/// </remarks>
	public Task<WorkspaceEditApplyResult> ApplyAsync(WorkspaceEdit edit, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(edit);

		return _options.Histories is { } histories
			? ApplyRecordedAsync(edit, histories, cancellationToken)
			: ApplyConfirmedAsync(edit, observer: null, cancellationToken);
	}

	// The apply joins the undo group of the calling flow, or opens its own, so the recorders of the views and the entry of the other files land in
	// one step, and the group saves whatever happened, because the changes that were made are made.
	private async Task<WorkspaceEditApplyResult> ApplyRecordedAsync(
		WorkspaceEdit edit,
		DocumentHistoryTracker histories,
		CancellationToken cancellationToken
	)
	{
		using UndoGroup group = histories.UndoTracker.BeginGroup(_options.UndoDescription, _options.ResolveAuthor?.Invoke());

		using var recorder = new WorkspaceEditRecorder(histories, _coordinator, _options, group);

		try
		{
			return await ApplyConfirmedAsync(edit, recorder, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			recorder.Complete();
		}
	}

	// The confirmation comes first and runs before the first await, on the thread of the caller, so nothing is opened, published or changed
	// for an edit that the host declines.
	private async Task<WorkspaceEditApplyResult> ApplyConfirmedAsync(
		WorkspaceEdit edit,
		IWorkspaceEditObserver? observer,
		CancellationToken cancellationToken
	)
	{
		WorkspaceEditConfirmationOutcome confirmation = WorkspaceEditConfirmationOutcome.NotRequired;

		if (edit.NeedsConfirmation)
		{
			confirmation = await ConfirmAsync(edit.AnnotationGroups, cancellationToken).ConfigureAwait(false);

			if (confirmation != WorkspaceEditConfirmationOutcome.Accepted)
				return WithVerdict(Refused(confirmation, _coordinator.Documents.Options));
		}

		if (observer?.TakePlaces(edit) is { Count: > 0 } held)
			return WithVerdict(Refused(confirmation, _coordinator.Documents.Options, held));

		WorkspaceEditApplyResult applied = await (
			edit.HasResourceOperations
				? ApplyOrderedAsync(edit, observer, cancellationToken)
				: ApplyObservedTextAsync(edit, observer, cancellationToken)
		).ConfigureAwait(false);

		return WithVerdict(
			applied with
			{
				Confirmation = confirmation,
			}
		);
	}

	// The verdict is read from the detail members, in the order the apply can end. The apply stops at the first step that does not complete, so
	// a failed file operation and a refused plan never come together. A canceled token ends the apply as Canceled while nothing changed, and as
	// PartiallyApplied after a change, as the replacement result reports it.
	private static WorkspaceEditApplyResult WithVerdict(WorkspaceEditApplyResult result)
	{
		if (result.Confirmation is WorkspaceEditConfirmationOutcome.Declined or WorkspaceEditConfirmationOutcome.NoHook)
		{
			return result with
			{
				Outcome = WorkspaceEditApplyOutcome.NotConfirmed,
			};
		}

		ResourceOperationResult? failedStep = result.ResourceOperations.FirstOrDefault(static step =>
			step.Outcome == ResourceOperationOutcome.Failed
		);
		bool stepCanceled = failedStep?.Failure?.Code == DocumentOperationFailureCodes.Canceled;

		if (failedStep is not null && !stepCanceled)
		{
			return result with
			{
				Outcome = WorkspaceEditApplyOutcome.ResourceOperationFailed,
				Failure = failedStep.Failure,
			};
		}

		if (failedStep is null && !result.Plan.Succeeded)
		{
			return result with
			{
				Outcome = WorkspaceEditApplyOutcome.PlanRefused,
			};
		}

		DocumentReplacementOutcome? replacement = result.Replacement?.Outcome;

		if (failedStep is null && replacement == DocumentReplacementOutcome.Applied)
		{
			return result with
			{
				Outcome = WorkspaceEditApplyOutcome.Applied,
			};
		}

		bool changed =
			result.Replacement is { ChangedDocumentUris.Count: > 0 }
			|| result.ResourceOperations.Any(static step => step.Outcome == ResourceOperationOutcome.Applied);

		return result with
		{
			Outcome = (stepCanceled || replacement == DocumentReplacementOutcome.Canceled) && !changed
				? WorkspaceEditApplyOutcome.Canceled
				: WorkspaceEditApplyOutcome.PartiallyApplied,

			Failure = failedStep?.Failure ?? result.Replacement?.Failure,
		};
	}

	private async Task<WorkspaceEditConfirmationOutcome> ConfirmAsync(
		IReadOnlyList<ChangeAnnotationGroup> groups,
		CancellationToken cancellationToken
	)
	{
		if (_confirmAnnotatedEditAsync is not { } confirmAsync)
			return WorkspaceEditConfirmationOutcome.NoHook;

		if (cancellationToken.IsCancellationRequested)
			return WorkspaceEditConfirmationOutcome.Canceled;

		try
		{
			return await confirmAsync(groups, cancellationToken).ConfigureAwait(false)
				? WorkspaceEditConfirmationOutcome.Accepted
				: WorkspaceEditConfirmationOutcome.Declined;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The token that the caller passed ended the question, which ends the apply as a cancellation does.
			return WorkspaceEditConfirmationOutcome.Canceled;
		}
	}

	// A refused edit reports what a cancellation before the plan reports: a plan that names nothing to change. A cancellation also carries its canceled
	// replacement result, and a decline carries none, because nothing was canceled.
	private static WorkspaceEditApplyResult Refused(
		WorkspaceEditConfirmationOutcome confirmation,
		DocumentStoreOptions options,
		IReadOnlyList<WorkspaceEditPlanIssue>? issues = null
	)
	{
		if (confirmation == WorkspaceEditConfirmationOutcome.Canceled)
			return CanceledBeforeThePlan(options) with { Confirmation = confirmation };

		return new WorkspaceEditApplyResult(
			new WorkspaceEditPlan(targets: [], issues: issues ?? []),
			Replacement: null,
			new Dictionary<DocumentUri, DocumentViewSynchronizationResult>(options.IdentityPolicy.Comparer)
		)
		{
			Confirmation = confirmation,
		};
	}

	// Carries out the steps in the order the edit lists them: a run of text edits is planned and replaced as a whole, each file operation
	// runs on its own, and the first step that does not complete ends the apply, which keeps the steps before it. That is the abort handling
	// the client advertises.
	private async Task<WorkspaceEditApplyResult> ApplyOrderedAsync(
		WorkspaceEdit edit,
		IWorkspaceEditObserver? observer,
		CancellationToken cancellationToken
	)
	{
		var runner = new ResourceOperationRunner(_coordinator, _openOptions);

		List<WorkspaceEditApplyResult> texts = [];
		List<ResourceOperationResult> operations = [];

		IReadOnlyList<WorkspaceChange> changes = edit.Changes;
		int index = 0;

		while (index < changes.Count)
		{
			if (changes[index] is ResourceOperation operation)
			{
				ResourceOperationResult done = await RunObservedAsync(runner, operation, observer, cancellationToken).ConfigureAwait(false);

				operations.Add(done);
				index++;

				if (done.Outcome == ResourceOperationOutcome.Failed)
					break;

				continue;
			}

			List<TextDocumentEdit> run = [];

			for (; index < changes.Count && changes[index] is TextDocumentEdit documentEdit; index++)
				run.Add(documentEdit);

			WorkspaceEditApplyResult applied = await ApplyObservedTextAsync(new WorkspaceEdit(run), observer, cancellationToken)
				.ConfigureAwait(false);

			texts.Add(applied);

			if (!applied.Plan.Succeeded || applied.Replacement is { Outcome: not DocumentReplacementOutcome.Applied })
				break;
		}

		return Combine(texts, operations, _coordinator.Documents.Options);
	}

	// A create leaves an empty file, also where a file was that a view shows.
	private static async Task<ResourceOperationResult> RunObservedAsync(
		ResourceOperationRunner runner,
		ResourceOperation operation,
		IWorkspaceEditObserver? observer,
		CancellationToken cancellationToken
	)
	{
		using DocumentTextChange? change = operation is CreateFile create ? observer?.BeginTextChange(create.DocumentUri, string.Empty) : null;

		ResourceOperationResult done = await runner.RunAsync(operation, cancellationToken).ConfigureAwait(false);

		if (done.Outcome == ResourceOperationOutcome.Applied)
			change?.Complete();

		observer?.ResourceOperationRan(done, change);
		return done;
	}

	// The result of an ordered apply speaks as the result of a text-only apply does: the plan lists the targets and issues of every text step that
	// was planned, and the replacement the confirmed replacements of the steps that ran.
	private static WorkspaceEditApplyResult Combine(
		List<WorkspaceEditApplyResult> texts,
		List<ResourceOperationResult> operations,
		DocumentStoreOptions options
	)
	{
		var plan = new WorkspaceEditPlan(
			targets: [.. texts.SelectMany(static text => text.Plan.Targets)],
			issues: [.. texts.SelectMany(static text => text.Plan.Issues)]
		);

		Dictionary<DocumentUri, DocumentViewSynchronizationResult> viewSynchronization = new(options.IdentityPolicy.Comparer);

		foreach (WorkspaceEditApplyResult text in texts)
		{
			foreach ((DocumentUri documentUri, DocumentViewSynchronizationResult synchronization) in text.ViewSynchronization)
				viewSynchronization[documentUri] = synchronization;
		}

		Dictionary<DocumentUri, DocumentSaveResult> failedSaves = new(options.IdentityPolicy.Comparer);

		foreach (WorkspaceEditApplyResult text in texts)
		{
			foreach ((DocumentUri documentUri, DocumentSaveResult failed) in text.FailedSaves)
				failedSaves[documentUri] = failed;
		}

		return new WorkspaceEditApplyResult(plan, CombineReplacements(texts, plan.Succeeded, options), viewSynchronization)
		{
			OpenedDocuments = [.. texts.SelectMany(static text => text.OpenedDocuments).Distinct(options.IdentityPolicy.Comparer)],
			SavedDocuments = [.. texts.SelectMany(static text => text.SavedDocuments)],
			NotSavedDocuments = [.. texts.SelectMany(static text => text.NotSavedDocuments)],
			NotClosedDocuments = [.. texts.SelectMany(static text => text.NotClosedDocuments).Distinct(options.IdentityPolicy.Comparer)],
			FailedSaves = failedSaves,
			ResourceOperations = operations,
		};
	}

	private static DocumentReplacementResult? CombineReplacements(
		List<WorkspaceEditApplyResult> texts,
		bool planSucceeded,
		DocumentStoreOptions options
	)
	{
		List<DocumentReplacementResult> replacements = [.. texts.Select(static text => text.Replacement).OfType<DocumentReplacementResult>()];

		// An edit of file operations alone has no text to replace, which is a completed replacement of nothing, as an edit that changes no text is.
		if (replacements.Count == 0)
			return planSucceeded ? DocumentReplacementResult.Applied([], [], options) : null;

		if (replacements.Count == 1)
			return replacements[0];

		var targetResults = replacements.SelectMany(static replacement => replacement.TargetResults).ToList();
		List<DocumentReplacementChange> changes = [.. replacements.SelectMany(static replacement => replacement.Changes)];

		DocumentReplacementResult last = replacements[^1];

		if (last.Outcome == DocumentReplacementOutcome.Applied)
			return DocumentReplacementResult.Applied(targetResults, changes, options);

		if (last.Outcome == DocumentReplacementOutcome.Canceled && changes.Count == 0)
			return DocumentReplacementResult.Canceled(targetResults, last.Failure, options);

		return DocumentReplacementResult.PartiallyApplied(
			targetResults,
			changes,
			unknownDocumentUris: [.. replacements.SelectMany(static replacement => replacement.UnknownDocumentUris)],

			failure: last.Failure
				?? new DocumentOperationFailure(DocumentOperationFailureCodes.Canceled, "The apply ended before every text step completed."),

			options
		);
	}

	private async Task<WorkspaceEditApplyResult> ApplyObservedTextAsync(
		WorkspaceEdit edit,
		IWorkspaceEditObserver? observer,
		CancellationToken cancellationToken
	)
	{
		WorkspaceEditApplyResult result = await ApplyTextAsync(edit, observer, cancellationToken).ConfigureAwait(false);

		observer?.TextEditsApplied(result);

		return result;
	}

	private async Task<WorkspaceEditApplyResult> ApplyTextAsync(
		WorkspaceEdit edit,
		IWorkspaceEditObserver? observer,
		CancellationToken cancellationToken
	)
	{
		List<DocumentUri> opened = [];
		WorkspaceEditApplyResult result = await ApplyTextCoreAsync(edit, observer, opened, cancellationToken).ConfigureAwait(false);

		return result with
		{
			OpenedDocuments = opened,
		};
	}

	private async Task<WorkspaceEditApplyResult> ApplyTextCoreAsync(
		WorkspaceEdit edit,
		IWorkspaceEditObserver? observer,
		List<DocumentUri> opened,
		CancellationToken cancellationToken
	)
	{
		IDocumentReader documents = _coordinator.Documents;
		DocumentUriComparer comparer = documents.Options.IdentityPolicy.Comparer;
		List<DocumentUri> documentUris = [.. edit.DocumentEdits.Select(documentEdit => documentEdit.DocumentUri).Distinct(comparer)];
		Dictionary<DocumentUri, WorkspaceEditPlanIssue> issues = new(comparer);
		Dictionary<DocumentUri, long> publishedVersions = new(comparer);

		// Every untracked document opens before the first publication, so the publications and the plan follow each other closely.
		if (_openOptions is { } openOptions)
		{
			foreach (DocumentUri documentUri in documentUris)
			{
				if (cancellationToken.IsCancellationRequested)
					return CanceledBeforeThePlan(documents.Options);

				if (documents.TryGetSnapshot(documentUri, out _))
					continue;

				// The store opens files only, so an untracked document that is no file has nothing to open.
				if (documentUri.LocalPath is not { } filePath)
				{
					issues[documentUri] = new WorkspaceEditPlanIssue(documentUri, WorkspaceEditPlanIssueKind.DocumentNotTracked);
					continue;
				}

				DocumentViewCoordinatorOpenResult open = await _coordinator.OpenAsync(filePath, openOptions, cancellationToken).ConfigureAwait(false);

				if (!open.Succeeded)
					issues[documentUri] = new WorkspaceEditPlanIssue(documentUri, WorkspaceEditPlanIssueKind.DocumentNotTracked, open);
				else if (open.StoreResult is { Outcome: DocumentOpenOutcome.Opened })
					opened.Add(documentUri);
			}
		}

		foreach (DocumentUri documentUri in documentUris)
		{
			if (cancellationToken.IsCancellationRequested)
				return CanceledBeforeThePlan(documents.Options);

			if (issues.ContainsKey(documentUri))
				continue;

			DocumentViewCoordinatorPublicationResult published = await _coordinator
				.PublishPendingEditsAsync(documentUri, cancellationToken)
				.ConfigureAwait(false);

			if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
				return CanceledBeforeThePlan(documents.Options);

			// The version the publication left is the one the plan must read, so a later publication is a plan issue, not text the edit addresses.
			if (published.ViewSynchronization.Outcome != DocumentViewSynchronizationOutcome.Synchronized)
				issues[documentUri] = new WorkspaceEditPlanIssue(documentUri, WorkspaceEditPlanIssueKind.PendingEditsNotPublished);
			else if (published.Snapshot is { } snapshot)
				publishedVersions[documentUri] = snapshot.Version;
		}

		if (cancellationToken.IsCancellationRequested)
			return CanceledBeforeThePlan(documents.Options);

		WorkspaceEditPlan plan = WorkspaceEditPlanner.Plan(
			edit,
			documents,
			preparationIssues: issues,
			publishedVersions,
			checkDocumentVersions: _checkDocumentVersions
		);

		Dictionary<DocumentUri, DocumentViewSynchronizationResult> viewSynchronization = new(comparer);

		if (!plan.Succeeded)
			return new WorkspaceEditApplyResult(plan, Replacement: null, viewSynchronization);

		// A replacement that does not reach the store cancels this source, so the replacements end as a cancellation does.
		using var replacements = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		var applier = new DocumentReplacementApplier(
			documents,
			(request, token) => ReplaceAsync(request, observer, replacements, viewSynchronization, cancellationToken: token),
			_replacementOptions
		);

		DocumentReplacementResult replacement = await applier.ApplyAsync(plan.Targets, replacements.Token).ConfigureAwait(false);

		WorkspaceEditApplyResult applied = new(plan, replacement, viewSynchronization);

		if (!_saveUnattachedDocuments)
			return applied;

		WorkspaceEditApplyResult saved = await SaveUnattachedDocumentsAsync(applied, replacement, documents, cancellationToken).ConfigureAwait(false);

		return _closeSavedOpenedDocuments
			? await CloseSavedOpenedDocumentsAsync(saved, opened, comparer, cancellationToken).ConfigureAwait(false)
			: saved;
	}

	// Each changed document that no view shows is saved on its own, and a failed save is reported without touching the
	// others. The replacement already reached the store, and a document that a view shows is left for the user who sees it to
	// save. Only a completed replacement is saved, so a file never holds half of an edit, and the other changed documents
	// are reported as not saved.
	private async Task<WorkspaceEditApplyResult> SaveUnattachedDocumentsAsync(
		WorkspaceEditApplyResult applied,
		DocumentReplacementResult replacement,
		IDocumentReader documents,
		CancellationToken cancellationToken
	)
	{
		bool saves = replacement.Outcome == DocumentReplacementOutcome.Applied && !cancellationToken.IsCancellationRequested;

		List<DocumentSnapshot> saved = [];
		List<DocumentSnapshot> notSaved = [];

		Dictionary<DocumentUri, DocumentSaveResult> failed = new(documents.Options.IdentityPolicy.Comparer);

		foreach (DocumentUri changed in replacement.ChangedDocumentUris)
		{
			if (_coordinator.GetAttachedViews(changed).Count > 0 || !documents.TryGetSnapshot(changed, out DocumentSnapshot? current))
				continue;

			if (!saves)
			{
				notSaved.Add(current);
				continue;
			}

			DocumentViewCoordinatorDocumentResult<DocumentSaveResult> result = await _coordinator
				.SaveWhenFreeAsync(current, cancellationToken)
				.ConfigureAwait(false);

			if (result.StoreResult is { Outcome: DocumentSaveOutcome.Saved, Snapshot: { } written })
				saved.Add(written);
			else if (result.StoreResult is { } rejected)
				failed[changed] = rejected;
		}

		return applied with
		{
			SavedDocuments = saved,
			NotSavedDocuments = notSaved,
			FailedSaves = failed,
		};
	}

	// A saved document is clean, so the store need not keep the ones this apply opened. A close that does not happen leaves the document tracked,
	// and the result lists it for the host to close again; a document that is not tracked any more is what the close asks for.
	private async Task<WorkspaceEditApplyResult> CloseSavedOpenedDocumentsAsync(
		WorkspaceEditApplyResult applied,
		List<DocumentUri> opened,
		DocumentUriComparer comparer,
		CancellationToken cancellationToken
	)
	{
		List<DocumentUri> notClosed = [];
		HashSet<DocumentUri> openedByTheApply = new(opened, comparer);

		foreach (DocumentSnapshot saved in applied.SavedDocuments)
		{
			if (!openedByTheApply.Contains(saved.DocumentUri))
				continue;

			DocumentViewCoordinatorDocumentResult<DocumentCloseResult> closed = await _coordinator
				.CloseWhenFreeAsync(saved, cancellationToken)
				.ConfigureAwait(false);

			if (closed.StoreResult is not { Outcome: DocumentCloseOutcome.Closed or DocumentCloseOutcome.DocumentNotFound })
				notClosed.Add(saved.DocumentUri);
		}

		return applied with
		{
			NotClosedDocuments = notClosed,
		};
	}

	// A cancellation before the plan reports what a cancellation before the first replacement does: a canceled replacement result, here with no
	// target, beside a plan that names nothing to change, because no document was planned and none changed.
	private static WorkspaceEditApplyResult CanceledBeforeThePlan(DocumentStoreOptions options)
	{
		var failure = new DocumentOperationFailure(DocumentOperationFailureCodes.Canceled, "The apply was canceled before the edit was planned.");

		return new WorkspaceEditApplyResult(
			new WorkspaceEditPlan(targets: [], issues: []),
			DocumentReplacementResult.Canceled(targetResults: [], failure, options),
			new Dictionary<DocumentUri, DocumentViewSynchronizationResult>(options.IdentityPolicy.Comparer)
		);
	}

	// A replacement the store rejects, such as a stale one after the user typed meanwhile, is a target that was not applied; it is not retried,
	// because the edit addressed the text the plan read. One that another operation holds up waits for it.
	private async Task<DocumentReplacementAttemptResult> ReplaceAsync(
		DocumentReplaceRequest request,
		IWorkspaceEditObserver? observer,
		CancellationTokenSource replacements,
		Dictionary<DocumentUri, DocumentViewSynchronizationResult> viewSynchronization,
		CancellationToken cancellationToken
	)
	{
		using DocumentTextChange? change = observer?.BeginTextChange(request.Identity.DocumentUri, request.Content);
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced;

		try
		{
			replaced = await _coordinator.ReplaceWhenFreeAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			// The coordinator returns a result once the store changed the document, so a throw means the store was not reached: a stopped
			// coordinator, a disposed store or a dispatcher that rejected the action. The replacements end as a cancellation does, with the fault.
			await replacements.CancelAsync().ConfigureAwait(false);
			throw new OperationCanceledException("The replacement did not reach the store.", exception, replacements.Token);
		}

		viewSynchronization[request.Identity.DocumentUri] = replaced.ViewSynchronization;

		if (replaced.StoreResult is { Applied: true })
			change?.Complete();

		if (replaced.StoreResult is { Outcome: DocumentMutationOutcome.Changed, Snapshot: { } changed } && change is not null)
			observer?.TextChanged(change, changed);

		if (replaced.StoreResult is { } storeResult)
			return DocumentReplacementAttemptResult.Reached(storeResult);

		string viewIds = string.Join(", ", replaced.ViewSynchronization.Issues.Select(issue => issue.ViewId));

		return DocumentReplacementAttemptResult.Refused(
			new DocumentOperationFailure(
				DocumentViewOperationFailureCodes.ViewHoldsPendingEdits,
				$"The views {viewIds} of '{request.Identity.DocumentUri}' hold edits the store does not have, so the language-server edit was not applied over them."
			)
		);
	}
}
