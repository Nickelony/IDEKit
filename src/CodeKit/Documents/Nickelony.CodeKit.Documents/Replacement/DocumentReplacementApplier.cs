using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>
/// Applies prepared whole-content document replacements through the document store, with no-op detection and non-atomic
/// partial results.
/// </summary>
/// <remarks>
/// Narrower than the Language Server Protocol's <c>WorkspaceEdit</c>:
/// it applies prepared whole-content replacements and does not create, rename, delete, or compute edits from scratch.
/// Targets are processed in list order and the operation is non-atomic, so a confirmed change stays
/// applied when a later target fails. Each replacement completes before the next target is attempted. A no-op target
/// or a <see cref="DocumentMutationOutcome.Unchanged"/> result writes nothing and adds no change record.
/// </remarks>
public sealed class DocumentReplacementApplier
{
	private readonly Func<DocumentReplaceRequest, CancellationToken, Task<DocumentReplacementAttemptResult>> _replaceAsync;
	private readonly DocumentStoreOptions _storeOptions;
	private readonly bool _continueOnFailure;

	/// <summary>Creates an applier that replaces documents through <paramref name="replaceAsync"/>.</summary>
	/// <param name="documents">
	/// The documents the replacements reach, whose <see cref="IDocumentReader.Options"/> identity policy compares the
	/// document URIs of the targets and results.
	/// </param>
	/// <param name="replaceAsync">
	/// Replaces the logical content of one tracked document and returns the store's result, such as the result
	/// of <see cref="IDocumentStore.Replace"/> in a completed task, or refuses before it reaches the document.
	/// Called once for each target that changes a document (a target that writes nothing is applied without a call), in
	/// target order, and never while an earlier call runs. The first call runs on the thread that called
	/// <see cref="ApplyAsync"/>, and later calls on the thread that completed the previous one, usually a pool thread,
	/// so a delegate that reaches a UI member does so through a dispatcher.
	/// </param>
	/// <param name="options">
	/// The behavior choices of the applier; the default stops at the first target that is not applied.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documents"/> or <paramref name="replaceAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The delegate receives the token passed to <see cref="ApplyAsync"/>, and it reports that token as canceled,
	/// with <see cref="DocumentMutationOutcome.Canceled"/> or an <see cref="OperationCanceledException"/>
	/// of that token, only before it reaches the document. The identity policy de-duplicates the changed
	/// and unknown document URIs of the results, and groups the targets that share a document under any spelling,
	/// for version chaining and same-document rejection propagation. The applier reads the policy from the reader,
	/// so neither can drift from document identity.
	/// </remarks>
	public DocumentReplacementApplier(
		IDocumentReader documents,
		Func<DocumentReplaceRequest, CancellationToken, Task<DocumentReplacementAttemptResult>> replaceAsync,
		DocumentReplacementApplierOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(documents);
		ArgumentNullException.ThrowIfNull(replaceAsync);

		_replaceAsync = replaceAsync;
		_storeOptions = documents.Options;
		_continueOnFailure = (options ?? DocumentReplacementApplierOptions.Default).ContinueOnFailure;
	}

	/// <summary>
	/// Applies prepared replacements in order, stopping at the first target whose result is not applied
	/// unless the applier was constructed with <see cref="DocumentReplacementApplierOptions.ContinueOnFailure"/>.
	/// </summary>
	/// <param name="targets">The prepared replacements to apply.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the application before the next target is attempted.
	/// </param>
	/// <returns>The application result with the per-target outcomes and the confirmed changes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="targets"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="targets"/> contains an invalid entry:
	/// <list type="bullet">
	/// <item><description>A <see langword="null"/> entry.</description></item>
	/// <item><description>An entry whose identity carries no document URI.</description></item>
	/// <item>
	/// <description>
	/// An entry whose <see cref="DocumentReplacementTarget.AfterFileFormat"/> asks for a byte-order mark
	/// that its encoding does not support.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// The replacement delegate threw an <see cref="OperationCanceledException"/> of another token.
	/// </exception>
	/// <remarks>
	/// The targets are validated before the returned task starts, so an argument error throws from the call. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreConcurrencyGuide.md#version-chaining-and-rejection">document store concurrency guide</see>
	/// describes the outcome of each target and the stop at the first target that is not applied.
	/// </remarks>
	public Task<DocumentReplacementResult> ApplyAsync(IReadOnlyList<DocumentReplacementTarget> targets, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(targets);

		ValidateTargets(targets);

		return ApplyCoreAsync(targets, cancellationToken);
	}

	private async Task<DocumentReplacementResult> ApplyCoreAsync(
		IReadOnlyList<DocumentReplacementTarget> targets,
		CancellationToken cancellationToken
	)
	{
		if (targets.Count == 0)
			return CreateAppliedResult(changes: [], targetResults: [], _storeOptions);

		var state = new ApplicationState(_replaceAsync, _storeOptions, targets.Count);
		DocumentOperationFailure? firstFailure = null;

		for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
		{
			if (cancellationToken.IsCancellationRequested)
			{
				AddNotAppliedTargetResults(targets, state.TargetResults, targetIndex);

				return CreateCanceledOrPartialResult(
					documentChanges: state.DocumentChanges,
					targetResults: state.TargetResults,
					unknownDocumentUris: state.UnknownDocumentUris,
					firstFailure,
					storeOptions: _storeOptions
				);
			}

			TargetStep step = await state.ApplyAsync(targets[targetIndex], cancellationToken).ConfigureAwait(false);

			if (step.IsCanceled)
			{
				AddNotAppliedTargetResults(targets, state.TargetResults, targetIndex);

				return CreateCanceledOrPartialResult(
					documentChanges: state.DocumentChanges,
					targetResults: state.TargetResults,
					unknownDocumentUris: state.UnknownDocumentUris,
					firstFailure,
					storeOptions: _storeOptions,
					cancellation: step.Cancellation
				);
			}

			if (step.Failure is not { } failure)
				continue;

			firstFailure ??= failure;

			if (!_continueOnFailure)
			{
				AddNotAppliedTargetResults(targets, state.TargetResults, targetIndex + 1);

				return CreatePartialResult(
					documentChanges: state.DocumentChanges,
					targetResults: state.TargetResults,
					unknownDocumentUris: state.UnknownDocumentUris,
					failure,
					storeOptions: _storeOptions
				);
			}
		}

		return firstFailure is null
			? CreateAppliedResult(state.DocumentChanges, state.TargetResults, _storeOptions)
			: CreatePartialResult(
				documentChanges: state.DocumentChanges,
				targetResults: state.TargetResults,
				unknownDocumentUris: state.UnknownDocumentUris,
				failure: firstFailure,
				storeOptions: _storeOptions
			);
	}

	private static DocumentReplacementTargetResult CreateResult(
		DocumentReplacementTarget target,
		bool hasPreparedOperation,
		DocumentReplacementTargetOutcome outcome,
		DocumentOperationFailure? failure,
		long? observedVersion
	)
	{
		return new()
		{
			DocumentUri = target.Identity.DocumentUri,
			ExpectedVersion = target.Identity.Version,
			ObservedVersion = observedVersion,
			HasPreparedOperation = hasPreparedOperation,
			Outcome = outcome,
			Failure = failure,
		};
	}

	// Entries are validated up front, because a null entry would otherwise surface as a NullReferenceException while the
	// per-target results are built, and an unencodable format would otherwise surface as an unknown per-target outcome.
	private static void ValidateTargets(IReadOnlyList<DocumentReplacementTarget> targets)
	{
		for (int index = 0; index < targets.Count; index++)
		{
			if (targets[index] is null)
				throw new ArgumentException("A prepared replacement target cannot be null.", nameof(targets));

			DocumentReplacementTarget target = targets[index];

			if (target.Identity.DocumentUri is null)
				throw new ArgumentException("A prepared replacement target must carry a document URI in its identity.", nameof(targets));

			TextFileCodec.ValidateBom(target.AfterFileFormat.Encoding, target.AfterFileFormat.HasBom, $"targets[{index}].AfterFileFormat");
		}
	}

	private static void AddNotAppliedTargetResults(
		IReadOnlyList<DocumentReplacementTarget> targets,
		List<DocumentReplacementTargetResult> targetResults,
		int startIndex
	)
	{
		for (int index = startIndex; index < targets.Count; index++)
		{
			targetResults.Add(
				CreateResult(
					target: targets[index],
					hasPreparedOperation: HasPreparedReplacement(targets[index]),
					outcome: DocumentReplacementTargetOutcome.NotApplied,
					failure: null,
					observedVersion: null
				)
			);
		}
	}

	// A target has a prepared replacement operation when its content or format differs from the before state.
	private static bool HasPreparedReplacement(DocumentReplacementTarget target)
	{
		bool isSameContent = string.Equals(target.BeforeContent, target.AfterContent, StringComparison.Ordinal);

		return !isSameContent || target.BeforeFileFormat != target.AfterFileFormat;
	}

	// Store outcomes that prove the replacement did not touch the document: they are returned before
	// any mutation is applied.
	private static bool IsDeterministicRejection(DocumentMutationOutcome outcome)
	{
		return outcome
			is DocumentMutationOutcome.StaleVersion
				or DocumentMutationOutcome.StaleInstance
				or DocumentMutationOutcome.DocumentNotFound
				or DocumentMutationOutcome.OperationInProgress;
	}

	private static DocumentReplacementResult CreateAppliedResult(
		IReadOnlyList<DocumentReplacementChange> changes,
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		DocumentStoreOptions storeOptions
	)
	{
		return DocumentReplacementResult.Applied(targetResults, changes, storeOptions);
	}

	// No partial application exists when no failure occurred and no change was recorded: each processed target was a no-op or
	// already held the requested content, so the result is canceled instead of partially applied.
	private static DocumentReplacementResult CreateCanceledOrPartialResult(
		List<DocumentReplacementChange> documentChanges,
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<DocumentUri> unknownDocumentUris,
		DocumentOperationFailure? firstFailure,
		DocumentStoreOptions storeOptions,
		OperationCanceledException? cancellation = null
	)
	{
		if (firstFailure is null && documentChanges.Count == 0)
			return CreateCanceledResult(targetResults, storeOptions, cancellation);

		return CreatePartialResult(
			documentChanges,
			targetResults,
			unknownDocumentUris,

			failure: firstFailure
				?? new DocumentOperationFailure(
					DocumentOperationFailureCodes.Canceled,
					"The application was canceled before the target was applied.",
					cancellation
				),

			storeOptions
		);
	}

	private static DocumentReplacementResult CreateCanceledResult(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		DocumentStoreOptions storeOptions,
		OperationCanceledException? cancellation = null
	)
	{
		return DocumentReplacementResult.Canceled(
			targetResults,

			new DocumentOperationFailure(
				DocumentOperationFailureCodes.Canceled,
				"The application was canceled before any target changed a document.",
				cancellation
			),

			storeOptions
		);
	}

	private static DocumentReplacementResult CreatePartialResult(
		IReadOnlyList<DocumentReplacementChange> documentChanges,
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<DocumentUri> unknownDocumentUris,
		DocumentOperationFailure failure,
		DocumentStoreOptions storeOptions
	)
	{
		return DocumentReplacementResult.PartiallyApplied(targetResults, documentChanges, unknownDocumentUris, failure, storeOptions);
	}

	// How one target ended: applied, failed with the failure that explains it, or ended the whole application because the caller's token was canceled.
	private readonly struct TargetStep
	{
		private TargetStep(DocumentOperationFailure? failure, bool isCanceled, OperationCanceledException? cancellation)
		{
			Failure = failure;
			IsCanceled = isCanceled;
			Cancellation = cancellation;
		}

		internal static TargetStep Applied => default;

		internal DocumentOperationFailure? Failure { get; }

		internal bool IsCanceled { get; }

		internal OperationCanceledException? Cancellation { get; }

		internal static TargetStep Failed(DocumentOperationFailure failure) => new(failure, isCanceled: false, cancellation: null);

		internal static TargetStep Canceled(OperationCanceledException? cancellation) => new(failure: null, isCanceled: true, cancellation);
	}

	// The state of one application: the confirmed changes, the result of each target and the documents whose replacement did not apply. The applier
	// is reusable, so this state belongs to one call and not to the applier.
	private sealed class ApplicationState(
		Func<DocumentReplaceRequest, CancellationToken, Task<DocumentReplacementAttemptResult>> replaceAsync,
		DocumentStoreOptions storeOptions,
		int targetCount
	)
	{
		// One or more prepared changes can target the same document. The store advances the version on each accepted
		// replacement, so a later request for that document uses the version the earlier result confirmed, not its own stale
		// preflight version. The dictionary uses the configured identity comparer, so case-variant URIs count as one document.
		private readonly Dictionary<DocumentUri, long> _observedVersions = new(storeOptions.IdentityPolicy.Comparer);

		// Documents whose replacement did not apply (deterministic rejection or unknown outcome). A
		// later target for the same document is not attempted: it was prepared against a document state
		// the applier has not confirmed, and a rejection must never authorize a later write against
		// state the application did not observe.
		private readonly HashSet<DocumentUri> _rejectedDocuments = new(storeOptions.IdentityPolicy.Comparer);

		internal List<DocumentReplacementChange> DocumentChanges { get; } = [];

		internal List<DocumentReplacementTargetResult> TargetResults { get; } = new(targetCount);

		internal List<DocumentUri> UnknownDocumentUris { get; } = [];

		internal async Task<TargetStep> ApplyAsync(DocumentReplacementTarget target, CancellationToken cancellationToken)
		{
			// A target whose before and after content and format match writes nothing, so it is applied
			// without consulting the store, and without being affected by an earlier rejection of a
			// different target for the same document.
			if (
				string.Equals(target.BeforeContent, target.AfterContent, StringComparison.Ordinal)
				&& target.BeforeFileFormat == target.AfterFileFormat
			)
			{
				// The store is not consulted, so the actual version is only observable when an earlier
				// target of the same document recorded one; otherwise, it is unknown.
				long? noOpVersion = _observedVersions.TryGetValue(target.Identity.DocumentUri, out long recordedVersion) ? recordedVersion : null;

				TargetResults.Add(
					CreateResult(
						target,
						hasPreparedOperation: false,
						outcome: DocumentReplacementTargetOutcome.Applied,
						failure: null,
						observedVersion: noOpVersion
					)
				);

				return TargetStep.Applied;
			}

			// Reaching this point with a rejected document requires ContinueOnFailure: without it the
			// application already returned when the rejection was recorded. A target that would write is
			// not attempted for a document whose replacement was not applied, because it was prepared
			// against a document state the applier has not confirmed.
			if (_rejectedDocuments.Contains(target.Identity.DocumentUri))
			{
				DocumentOperationFailure rejectedFailure = new(
					DocumentReplacementFailureCodes.TargetSkipped,
					$"The document '{target.Identity.DocumentUri}' was not replaced because an earlier target for the same document was not applied."
				);

				TargetResults.Add(
					CreateResult(
						target,
						hasPreparedOperation: HasPreparedReplacement(target),
						outcome: DocumentReplacementTargetOutcome.NotApplied,
						failure: rejectedFailure,
						observedVersion: null
					)
				);

				return TargetStep.Failed(rejectedFailure);
			}

			long effectiveVersion = _observedVersions.TryGetValue(target.Identity.DocumentUri, out long previousVersion)
				? previousVersion
				: target.Identity.Version;

			try
			{
				DocumentReplacementAttemptResult attempt = await replaceAsync(
						new DocumentReplaceRequest(
							new DocumentRequestIdentity(target.Identity.DocumentKey, target.Identity.DocumentUri, effectiveVersion),
							target.AfterContent,
							target.AfterFileFormat
						),

						cancellationToken
					)
					.ConfigureAwait(false);

				if (attempt.IsRefused)
				{
					// The delegate refused before it reached the document, so the target is known not to have changed it.
					return Reject(target, DocumentReplacementTargetOutcome.NotApplied, attempt.Failure);
				}

				DocumentMutationResult result = attempt.StoreResult;

				if (result.Outcome == DocumentMutationOutcome.Canceled)
				{
					// The delegate found the applier's token canceled before the document was reached, so the application ends as a
					// cancellation between targets does.
					return TargetStep.Canceled(cancellation: null);
				}

				if (RecordSuccessfulReplacement(target, result))
					return TargetStep.Applied;

				if (IsDeterministicRejection(result.Outcome))
				{
					// The store returns these outcomes before any mutation, so the replacement is known
					// not to have touched the document.
					return Reject(
						target,
						DocumentReplacementTargetOutcome.NotApplied,

						new DocumentOperationFailure(
							DocumentReplacementFailureCodes.TargetNotChanged,
							$"The document '{target.Identity.DocumentUri}' was not replaced: {result.Outcome}."
						)
					);
				}

				// The outcome is outside the store's vocabulary, so whether the document was
				// mutated cannot be established: the outcome is unknown, not "not changed".
				return Reject(
					target,
					DocumentReplacementTargetOutcome.StateUnknown,

					new DocumentOperationFailure(
						DocumentReplacementFailureCodes.TargetOutcomeUnknown,
						$"The document '{target.Identity.DocumentUri}' returned the unrecognized replacement outcome '{result.Outcome}'."
					)
				);
			}
			catch (OperationCanceledException exception)
				when (cancellationToken.IsCancellationRequested && exception.CancellationToken == cancellationToken)
			{
				// The delegate observed the applier's own token before it reached the document, so the target did not change it and the
				// application ends as a cancellation between targets does, with the exception attached.
				return TargetStep.Canceled(exception);
			}
			catch (OperationCanceledException)
			{
				// A cancellation of another token is not a target outcome: it propagates so the caller can
				// stop the session instead of receiving a per-target failure that hides the cancellation.
				throw;
			}
			catch (Exception exception)
			{
				return Reject(
					target,
					DocumentReplacementTargetOutcome.StateUnknown,
					new DocumentOperationFailure(DocumentReplacementFailureCodes.TargetApplicationFailed, exception.Message, exception)
				);
			}
		}

		// Records a target whose replacement did not apply and keeps later targets for its document from being attempted. An unknown
		// outcome also lists the document as one whose state cannot be established.
		private TargetStep Reject(DocumentReplacementTarget target, DocumentReplacementTargetOutcome outcome, DocumentOperationFailure failure)
		{
			_rejectedDocuments.Add(target.Identity.DocumentUri);

			if (outcome == DocumentReplacementTargetOutcome.StateUnknown)
				UnknownDocumentUris.Add(target.Identity.DocumentUri);

			TargetResults.Add(
				CreateResult(target, hasPreparedOperation: HasPreparedReplacement(target), outcome, failure, observedVersion: null)
			);

			return TargetStep.Failed(failure);
		}

		// Records a confirmed replacement: advances the version later targets for the same document use,
		// appends a change record for a Changed outcome, and adds the applied target result. Returns false
		// when the result is a rejection the caller maps next.
		private bool RecordSuccessfulReplacement(DocumentReplacementTarget target, DocumentMutationResult result)
		{
			if (!result.Applied)
				return false;

			// Only a confirmed replacement advances the version used by later targets for the same
			// document: a rejection carries a current-state snapshot of its own, and adopting that
			// version would authorize a later write against state the applier never observed. A
			// replacement delegate that confirms a mutation without returning a snapshot falls back to
			// the version the request was built with.
			_observedVersions[target.Identity.DocumentUri] = result.Snapshot?.Version ?? result.RequestedIdentity.Version;

			// Only a confirmed replacement produces a change record. An Unchanged result means the store
			// already held the requested content (for example after another writer applied it), so the
			// applier did not transform the document and recording BeforeContent -> AfterContent would
			// misreport the change to host undo tracking.
			if (result.Outcome == DocumentMutationOutcome.Changed)
			{
				DocumentChanges.Add(
					new DocumentReplacementChange
					{
						DocumentUri = target.Identity.DocumentUri,
						BeforeContent = target.BeforeContent,
						AfterContent = target.AfterContent,
						BeforeFileFormat = target.BeforeFileFormat,
						AfterFileFormat = target.AfterFileFormat,
					}
				);
			}

			// The store increments the document version before it creates the result snapshot, so the
			// snapshot carries the post-mutation version while the requested identity echoes the version
			// the request was built with.
			TargetResults.Add(
				CreateResult(
					target,
					hasPreparedOperation: HasPreparedReplacement(target),
					outcome: DocumentReplacementTargetOutcome.Applied,
					failure: null,
					observedVersion: result.Snapshot?.Version ?? result.RequestedIdentity.Version
				)
			);

			return true;
		}
	}
}
