using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed class DocumentReplacementApplierTests
{
	private static readonly string s_root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DocumentReplacementApplierTests"));

	// A named document is a file below a fixed folder, so the identity policy of the options under test applies to it.
	private static DocumentUri Document(string name) => TestDocumentUris.Of(Path.Combine(s_root, name));

	[TestMethod]
	public async Task ApplyAsync_EmptyTargets_CompletesWithoutChanges()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("No replacement expected."));

		DocumentReplacementResult result = await applier.ApplyAsync([], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.IsEmpty(result.Changes);
		Assert.IsEmpty(result.TargetResults);
		Assert.AreEqual(0, result.PreparedOperationCount);
	}

	[TestMethod]
	public async Task ApplyAsync_NoOpTargets_CompletesWithoutReplacement()
	{
		int replaceCount = 0;

		DocumentReplacementApplier applier = CreateApplier(_ =>
		{
			replaceCount++;
			throw new InvalidOperationException("No replacement expected.");
		});

		DocumentReplacementTarget target = CreateTarget("same.txt", "content", "content");
		DocumentReplacementResult result = await applier.ApplyAsync([target], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.IsEmpty(result.Changes);
		Assert.AreEqual(0, replaceCount);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);

		// The store is not consulted for a no-op target and no earlier target of the document
		// recorded a version, so the actual version is unknown instead of assumed.
		Assert.IsNull(result.TargetResults[0].ObservedVersion);
	}

	[TestMethod]
	public async Task ApplyAsync_NoOpAndChangedTargets_CountsOnlyChangedPreparations()
	{
		var requests = new List<DocumentReplaceRequest>();

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			requests.Add(request);

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: 1,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget noOp = CreateTarget("noop.txt", "same", "same");
		DocumentReplacementTarget changed = CreateTarget("changed.txt", "before", "after");

		DocumentReplacementResult result = await applier.ApplyAsync([noOp, changed], TestContext.CancellationToken);

		// A no-op target prepares no replacement operations, so the aggregate count reflects only
		// the targets whose content actually differs.
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.AreEqual(1, result.PreparedOperationCount);
		Assert.IsFalse(result.TargetResults[0].HasPreparedOperation);
		Assert.IsTrue(result.TargetResults[1].HasPreparedOperation);
		Assert.HasCount(1, result.Changes);
		Assert.HasCount(1, requests);
	}

	[TestMethod]
	public async Task ApplyAsync_AllTargetsApplied_CompletesWithChanges()
	{
		var requests = new List<DocumentReplaceRequest>();
		long version = 0;

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			requests.Add(request);

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: ++version,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.IsNotEmpty(result.Changes);
		Assert.HasCount(2, result.TargetResults);

		Assert.AreSequenceEqual([Document("first.txt"), Document("second.txt")], [.. result.ChangedDocumentUris], SequenceOrder.InAnyOrder);

		Assert.HasCount(2, requests);
		Assert.AreEqual("after", requests[0].Content);
		Assert.AreEqual("new", requests[1].Content);
		Assert.HasCount(2, result.Changes);

		// The replacement delegate returns bumped snapshot versions, so the post-mutation version is
		// reported instead of the caller's pre-mutation expected version (4).
		Assert.AreEqual(4, result.TargetResults[0].ExpectedVersion);
		Assert.AreEqual(1, result.TargetResults[0].ObservedVersion);
		Assert.AreEqual(4, result.TargetResults[1].ExpectedVersion);
		Assert.AreEqual(2, result.TargetResults[1].ObservedVersion);
	}

	[TestMethod]
	public async Task ApplyAsync_StoreUnchanged_MarksAppliedWithoutChangeRecord()
	{
		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(
			DocumentMutationOutcome.Unchanged,
			request.Identity,

			CreateSnapshot(
				content: request.Content,
				version: 7,
				documentKey: request.Identity.DocumentKey,
				documentId: request.Identity.DocumentUri.LocalPath!
			)
		));

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		// The store already held the requested content, so the desired end state holds and the target
		// is applied; no change record is produced because the applier did not transform the document.
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(7, result.TargetResults[0].ObservedVersion);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.IsEmpty(result.Changes);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	[DataRow(DocumentMutationOutcome.Changed, DisplayName = "Changed")]
	[DataRow(DocumentMutationOutcome.Unchanged, DisplayName = "Unchanged")]
	public async Task ApplyAsync_ResultWithoutSnapshotFallsBackToRequestedVersion(DocumentMutationOutcome outcome)
	{
		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(
			outcome,
			new(request.Identity.DocumentKey, request.Identity.DocumentUri, 42),
			Snapshot: null
		));

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		// No snapshot reports the post-mutation version, so the applier falls back to the version the
		// store echoed as requested instead of the caller's pre-mutation expected version (4).
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(4, result.TargetResults[0].ExpectedVersion);
		Assert.AreEqual(42, result.TargetResults[0].ObservedVersion);
	}

	[TestMethod]
	[DataRow(DocumentMutationOutcome.StaleVersion, DisplayName = "StaleVersion")]
	[DataRow(DocumentMutationOutcome.StaleInstance, DisplayName = "StaleInstance")]
	[DataRow(DocumentMutationOutcome.DocumentNotFound, DisplayName = "DocumentNotFound")]
	[DataRow(DocumentMutationOutcome.OperationInProgress, DisplayName = "OperationInProgress")]
	public async Task ApplyAsync_DeterministicRejection_MarksNotApplied(DocumentMutationOutcome outcome)
	{
		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(outcome, request.Identity, null));

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetNotChanged, result.TargetResults[0].Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_RejectedMutation_PartialResultMarksNotAppliedAndSkipsRemainder()
	{
		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(
			DocumentMutationOutcome.StaleVersion,
			request.Identity,
			null
		));

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetNotChanged, result.Failure?.Code);

		// Both replacements were prepared; the unreached target still reports its prepared operation.
		Assert.AreEqual(2, result.PreparedOperationCount);
		Assert.IsTrue(result.TargetResults[1].HasPreparedOperation);
	}

	[TestMethod]
	public async Task ApplyAsync_ReplaceThrows_PartialResultMarksUnknown()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("Store unavailable."));

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.StateUnknown, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.AreSequenceEqual([Document("first.txt")], [.. result.UnknownDocumentUris]);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetApplicationFailed, result.Failure?.Code);
		Assert.AreEqual("Store unavailable.", result.Failure?.Message);
	}

	[TestMethod]
	public async Task ApplyAsync_FailureAfterAppliedTarget_RetainsConfirmedChanges()
	{
		var requests = new List<DocumentReplaceRequest>();

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			requests.Add(request);

			if (request.Identity.DocumentUri == Document("second.txt"))
				return new DocumentMutationResult(DocumentMutationOutcome.OperationInProgress, request.Identity, null);

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: 1,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.Contains(Document("first.txt"), [.. result.ChangedDocumentUris]);
		Assert.IsEmpty(result.UnknownDocumentUris);
		Assert.HasCount(1, result.Changes);
		Assert.AreEqual("before", result.Changes[0].BeforeContent);
		Assert.AreEqual("after", result.Changes[0].AfterContent);
	}

	[TestMethod]
	public void ApplyAsync_NullTargetsIsAnArgumentError()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("No replacement expected."));
		Assert.ThrowsExactly<ArgumentNullException>(() => applier.ApplyAsync(null!, TestContext.CancellationToken));
	}

	[TestMethod]
	public void Constructor_NullDocumentsOrReplacerIsAnArgumentError()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentReplacementApplier(null!, (_, _) => throw new InvalidOperationException()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentReplacementApplier(new OptionsReader(), null!));
	}

	[TestMethod]
	public void ApplyAsync_NullTargetEntryIsAnArgumentError()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("No replacement expected."));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			applier.ApplyAsync([CreateTarget("first.txt", "before", "after"), null!], TestContext.CancellationToken)
		);

		Assert.AreEqual("targets", exception.ParamName);
	}

	[TestMethod]
	public async Task ApplyAsync_UsesConfiguredPathComparisonForChangedDocumentIds()
	{
		long version = 0;

		DocumentReplacementApplier caseInsensitive = CreateApplier(
			request => new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: ++version,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			),

			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive } }
		);

		DocumentReplacementApplier caseSensitive = CreateApplier(
			request => new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: ++version,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			),

			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } }
		);

		DocumentReplacementTarget first = CreateTarget("Doc.lua", "before", "after");
		DocumentReplacementTarget second = CreateTarget("doc.lua", "old", "new");

		DocumentReplacementResult insensitive = await caseInsensitive.ApplyAsync([first, second], TestContext.CancellationToken);
		DocumentReplacementResult sensitive = await caseSensitive.ApplyAsync([first, second], TestContext.CancellationToken);

		Assert.AreSequenceEqual([Document("Doc.lua")], [.. insensitive.ChangedDocumentUris]);
		Assert.AreSequenceEqual([Document("Doc.lua"), Document("doc.lua")], [.. sensitive.ChangedDocumentUris]);
	}

	[TestMethod]
	public async Task ApplyAsync_TwoTargetsForSameDocument_AppliesBothWithRefreshedExpectedVersion()
	{
		var requests = new List<DocumentReplaceRequest>();
		long version = 0;

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			requests.Add(request);

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: ++version,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget first = CreateTarget("same.txt", "one", "two");
		DocumentReplacementTarget second = CreateTarget("same.txt", "two", "three");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		// Both targets belong to the same document; the applier refreshes the expected version from
		// the first result, so the second replacement is not rejected with a stale version.
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[1].Outcome);
		Assert.HasCount(2, requests);
		Assert.AreEqual(4, requests[0].Identity.Version);
		Assert.AreEqual(1, requests[1].Identity.Version);
		Assert.HasCount(2, result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_NoOpTargetAfterAppliedTargetOfSameDocument_ReportsRecordedVersion()
	{
		long version = 0;

		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(
			DocumentMutationOutcome.Changed,
			request.Identity,

			CreateSnapshot(
				content: request.Content,
				version: ++version,
				documentKey: request.Identity.DocumentKey,
				documentId: request.Identity.DocumentUri.LocalPath!
			)
		));

		DocumentReplacementTarget applied = CreateTarget("same.txt", "before", "after");
		DocumentReplacementTarget noOp = CreateTarget("same.txt", "after", "after");

		DocumentReplacementResult result = await applier.ApplyAsync([applied, noOp], TestContext.CancellationToken);

		// The no-op target is not sent to the store, but the earlier target of the same document
		// recorded a version, so that version is reported instead of an unknown one.
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.AreEqual(1, result.TargetResults[0].ObservedVersion);
		Assert.AreEqual(1, result.TargetResults[1].ObservedVersion);
		Assert.IsNull(result.TargetResults[1].Failure);
		Assert.HasCount(1, result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_CanceledBeforeNextTarget_PartialResultMarksRemainderNotApplied()
	{
		using var cancellation = new CancellationTokenSource();
		long version = 0;

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			cancellation.Cancel();

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: ++version,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], cancellation.Token);

		// The confirmed change is retained; the remaining targets are not attempted and the result
		// reports the cancellation as its failure.
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
		Assert.HasCount(1, result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_ContinueOnFailure_AttemptsEveryTargetAndReportsFirstFailure()
	{
		var requests = new List<DocumentReplaceRequest>();

		DocumentReplacementApplier applier = CreateApplier(
			request =>
			{
				requests.Add(request);

				return request.Identity.DocumentUri.LocalPath!.EndsWith("first.txt", StringComparison.Ordinal)
					? new DocumentMutationResult(DocumentMutationOutcome.StaleVersion, request.Identity, null)
					: new DocumentMutationResult(
						DocumentMutationOutcome.Changed,
						request.Identity,

						CreateSnapshot(
							content: request.Content,
							version: 1,
							documentKey: request.Identity.DocumentKey,
							documentId: request.Identity.DocumentUri.LocalPath!
						)
					);
			},

			continueOnFailure: true
		);

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		// Every target is attempted; the first failure is reported while the confirmed change and
		// the later applied target remain in the result.
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.HasCount(2, requests);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[1].Outcome);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetNotChanged, result.Failure?.Code);
		Assert.HasCount(1, result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_TargetRejectedWithNewerSnapshot_LaterTargetOfSameDocumentIsNotApplied()
	{
		var requests = new List<DocumentReplaceRequest>();

		DocumentReplacementApplier applier = CreateApplier(
			request =>
			{
				requests.Add(request);

				// The store returns a rejection together with a current-state snapshot whose version is
				// newer than the request: the applier did not observe that state.
				return new DocumentMutationResult(
					DocumentMutationOutcome.StaleVersion,
					request.Identity,

					CreateSnapshot(
						content: "other writer",
						version: 9,
						documentKey: request.Identity.DocumentKey,
						documentId: request.Identity.DocumentUri.LocalPath!
					)
				);
			},

			continueOnFailure: true
		);

		DocumentReplacementTarget first = CreateTarget("same.txt", "one", "two");
		DocumentReplacementTarget second = CreateTarget("same.txt", "two", "three");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], TestContext.CancellationToken);

		// The rejection snapshot must not authorize the second write: the second target is prepared
		// against state the applier did not confirm, so only the first request reaches the store.
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.HasCount(1, requests);
		Assert.AreEqual(4, requests[0].Identity.Version);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.IsNull(result.TargetResults[1].ObservedVersion);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetSkipped, result.TargetResults[1].Failure?.Code);
		Assert.IsEmpty(result.Changes);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_NoOpTargetAfterRejectedTargetOfSameDocument_IsStillAppliedWithoutTheStore()
	{
		int requestCount = 0;

		DocumentReplacementApplier applier = CreateApplier(
			request =>
			{
				requestCount++;
				return new DocumentMutationResult(DocumentMutationOutcome.StaleVersion, request.Identity, null);
			},

			continueOnFailure: true
		);

		DocumentReplacementTarget rejected = CreateTarget("same.txt", "one", "two");
		DocumentReplacementTarget noOp = CreateTarget("same.txt", "two", "two");

		DocumentReplacementResult result = await applier.ApplyAsync([rejected, noOp], TestContext.CancellationToken);

		// A target that would write nothing is applied without consulting the store, so an earlier rejection
		// of a different target for the same document does not turn the no-op into a skipped target.
		Assert.AreEqual(1, requestCount);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[1].Outcome);
		Assert.IsNull(result.TargetResults[1].Failure);
	}

	[TestMethod]
	public async Task ApplyAsync_CanceledBeforeFirstTarget_ReportsCanceledWithoutChanges()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		int replaceCount = 0;

		DocumentReplacementApplier applier = CreateApplier(_ =>
		{
			replaceCount++;
			throw new InvalidOperationException("No replacement expected.");
		});

		DocumentReplacementTarget target = CreateTarget("first.txt", "before", "after");

		DocumentReplacementResult result = await applier.ApplyAsync([target], cancellation.Token);

		// Nothing was applied and no earlier failure exists, so the outcome is distinct from a partial
		// application: the outcome is Canceled and the target was not attempted.
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, replaceCount);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.IsEmpty(result.Changes);
		Assert.IsEmpty(result.ChangedDocumentUris);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_CanceledTokenBeforeAnyTarget_LeavesEvenNoOpTargetsNotAttempted()
	{
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		int replaceCount = 0;

		DocumentReplacementApplier applier = CreateApplier(_ =>
		{
			replaceCount++;
			throw new InvalidOperationException("No replacement expected.");
		});

		DocumentReplacementTarget noOp = CreateTarget("same.txt", "content", "content");
		DocumentReplacementTarget changed = CreateTarget("other.txt", "before", "after");

		DocumentReplacementResult result = await applier.ApplyAsync([noOp, changed], cancellation.Token);

		// The cancellation is observed before the first target is processed, so even the satisfied
		// no-op is reported as not attempted and the outcome stays Canceled without changes.
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, replaceCount);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_CancellationAfterUnchangedTarget_ReportsCanceledWithProcessedTarget()
	{
		using var cancellation = new CancellationTokenSource();

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			// The document already holds the requested content and the host cancels while the
			// replacement call is in flight, so no target transformed the document.
			cancellation.Cancel();

			return new DocumentMutationResult(
				DocumentMutationOutcome.Unchanged,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: 1,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		DocumentReplacementTarget first = CreateTarget("first.txt", "before", "after");
		DocumentReplacementTarget second = CreateTarget("second.txt", "old", "new");

		DocumentReplacementResult result = await applier.ApplyAsync([first, second], cancellation.Token);

		// No target failed and no change was recorded: the processed target stays applied while the canceled
		// outcome carries no changes.
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure!.Code);
		Assert.AreEqual(DocumentReplacementTargetOutcome.Applied, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[1].Outcome);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_FormatOnlyChange_ReachesStoreAndRecordsFormats()
	{
		var requests = new List<DocumentReplaceRequest>();

		DocumentReplacementApplier applier = CreateApplier(request =>
		{
			requests.Add(request);

			return new DocumentMutationResult(
				DocumentMutationOutcome.Changed,
				request.Identity,

				CreateSnapshot(
					content: request.Content,
					version: 1,
					documentKey: request.Identity.DocumentKey,
					documentId: request.Identity.DocumentUri.LocalPath!
				)
			);
		});

		TextFileFormat bomFormat = new(TextEncoding.Utf8, true, LineTerminatorStyle.Lf);

		DocumentReplacementTarget target = CreateTarget(
			documentId: "same.txt",
			beforeContent: "content",
			afterContent: "content",
			beforeFileFormat: TestSnapshots.FileFormat,
			afterFileFormat: bomFormat
		);

		DocumentReplacementResult result = await applier.ApplyAsync([target], TestContext.CancellationToken);

		// A format-only change is a real change: the store is consulted and the change record carries
		// both formats even though the content is unchanged.
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.HasCount(1, requests);
		Assert.AreEqual(1, result.PreparedOperationCount);
		Assert.HasCount(1, result.Changes);
		Assert.AreEqual(TestSnapshots.FileFormat, result.Changes[0].BeforeFileFormat);
		Assert.AreEqual(bomFormat, result.Changes[0].AfterFileFormat);
	}

	[TestMethod]
	public async Task ApplyAsync_DelegateThrowsOperationCanceled_Propagates()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new OperationCanceledException("Host canceled."));

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public void ApplyAsync_AMissingDocumentUri_IsAnArgumentError()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("No replacement expected."));

		DocumentReplacementTarget target = CreateTarget("first.txt", "before", "after") with
		{
			Identity = new(new DocumentKey(Guid.NewGuid()), null!, 4),
		};

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => applier.ApplyAsync([target], TestContext.CancellationToken));

		Assert.AreEqual("targets", exception.ParamName);
	}

	[TestMethod]
	public void ApplyAsync_UnencodableFormat_IsAnArgumentError()
	{
		DocumentReplacementApplier applier = CreateApplier(_ => throw new InvalidOperationException("No replacement expected."));

		DocumentReplacementTarget target = CreateTarget(
			documentId: "first.txt",
			beforeContent: "before",
			afterContent: "after",
			afterFileFormat: new TextFileFormat(TextEncoding.Windows1252, true, LineTerminatorStyle.Lf)
		);

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => applier.ApplyAsync([target], TestContext.CancellationToken));

		Assert.AreEqual("targets[0].AfterFileFormat", exception.ParamName);
	}

	[TestMethod]
	public async Task ApplyAsync_UnrecognizedStoreOutcome_MarksUnknownWithOutcomeUnknownCode()
	{
		DocumentReplacementApplier applier = CreateApplier(request => new DocumentMutationResult(
			(DocumentMutationOutcome)42,
			request.Identity,
			null
		));

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.StateUnknown, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetOutcomeUnknown, result.Failure?.Code);
		Assert.AreSequenceEqual([Document("first.txt")], [.. result.UnknownDocumentUris]);
	}

	[TestMethod]
	public async Task ApplyAsync_PassesItsTokenToEachReplacement()
	{
		using var cancellation = new CancellationTokenSource();
		List<CancellationToken> tokens = [];

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(request, cancellationToken) =>
			{
				tokens.Add(cancellationToken);
				return Task.FromResult(Reached(new DocumentMutationResult(DocumentMutationOutcome.Unchanged, request.Identity, null)));
			}
		);

		await applier.ApplyAsync([CreateTarget("first.txt", "before", "after"), CreateTarget("second.txt", "old", "new")], cancellation.Token);

		Assert.AreSequenceEqual([cancellation.Token, cancellation.Token], tokens);
	}

	[TestMethod]
	public async Task ApplyAsync_ReplacementThatThrowsBeforeReturningATask_MarksUnknown()
	{
		var applier = new DocumentReplacementApplier(new OptionsReader(), (_, _) => throw new InvalidOperationException("Store unavailable."));

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementTargetOutcome.StateUnknown, result.TargetResults[0].Outcome);
		Assert.AreEqual(DocumentReplacementFailureCodes.TargetApplicationFailed, result.Failure?.Code);
	}

	[TestMethod]
	public async Task ApplyAsync_SecondTargetOfADocument_WaitsForTheFirstReplacementAndUsesItsVersion()
	{
		var firstReplacement = new TaskCompletionSource<DocumentReplacementAttemptResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		List<DocumentReplaceRequest> requests = [];

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(request, _) =>
			{
				requests.Add(request);

				return requests.Count == 1
					? firstReplacement.Task
					: Task.FromResult(Reached(new DocumentMutationResult(DocumentMutationOutcome.Changed, request.Identity, null)));
			}
		);

		DocumentReplacementTarget first = CreateTarget("same.txt", "one", "two");

		Task<DocumentReplacementResult> applying = applier.ApplyAsync(
			[first, CreateTarget("same.txt", "two", "three")],
			TestContext.CancellationToken
		);

		Assert.HasCount(1, requests);

		firstReplacement.SetResult(
			Reached(
				new DocumentMutationResult(
					DocumentMutationOutcome.Changed,
					first.Identity,
					CreateSnapshot(content: "two", version: 5, documentKey: first.Identity.DocumentKey, documentId: "same.txt")
				)
			)
		);

		DocumentReplacementResult result = await applying;

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Outcome);
		Assert.HasCount(2, requests);
		Assert.AreEqual(5, requests[1].Identity.Version);
	}

	[TestMethod]
	public async Task ApplyAsync_ARefusedTarget_IsNotAppliedWithTheRefusalAndStopsTheApplication()
	{
		var refusal = new DocumentOperationFailure("Refused", "The views hold edits.");
		int requestCount = 0;

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(_, _) =>
			{
				requestCount++;
				return Task.FromResult(DocumentReplacementAttemptResult.Refused(refusal));
			}
		);

		DocumentReplacementResult result = await applier.ApplyAsync(
			[CreateTarget("first.txt", "before", "after"), CreateTarget("second.txt", "old", "new")],
			TestContext.CancellationToken
		);

		Assert.AreEqual(1, requestCount);
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.NotApplied, DocumentReplacementTargetOutcome.NotApplied],
			result.TargetResults.Select(target => target.Outcome)
		);

		Assert.AreSame(refusal, result.TargetResults[0].Failure);
		Assert.AreSame(refusal, result.Failure);
		Assert.IsEmpty(result.UnknownDocumentUris);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDelegateObservesTheCanceledTokenOfTheApplier_TheTargetIsNotAppliedAndTheResultIsPartial()
	{
		using var cancellation = new CancellationTokenSource();
		int requestCount = 0;

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			async (request, cancellationToken) =>
			{
				if (++requestCount == 2)
				{
					await cancellation.CancelAsync();
					cancellationToken.ThrowIfCancellationRequested();
				}

				return Reached(new DocumentMutationResult(DocumentMutationOutcome.Changed, request.Identity, null));
			}
		);

		DocumentReplacementResult result = await applier.ApplyAsync(
			[CreateTarget("first.txt", "before", "after"), CreateTarget("second.txt", "old", "new"), CreateTarget("third.txt", "a", "b")],
			cancellation.Token
		);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.Applied, DocumentReplacementTargetOutcome.NotApplied, DocumentReplacementTargetOutcome.NotApplied],
			result.TargetResults.Select(target => target.Outcome)
		);

		Assert.AreSequenceEqual([Document("first.txt")], result.ChangedDocumentUris);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDelegateObservesTheCanceledTokenBeforeAnyChange_TheResultIsCanceled()
	{
		using var cancellation = new CancellationTokenSource();

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			async (_, cancellationToken) =>
			{
				await cancellation.CancelAsync();
				cancellationToken.ThrowIfCancellationRequested();

				throw new InvalidOperationException("Not reached.");
			}
		);

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], cancellation.Token);

		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDelegateReportsACanceledMutation_TheTargetIsNotAppliedAndTheResultIsPartial()
	{
		int requestCount = 0;

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(request, _) =>
				Task.FromResult(
					Reached(
						new DocumentMutationResult(
							++requestCount == 2 ? DocumentMutationOutcome.Canceled : DocumentMutationOutcome.Changed,
							request.Identity,
							null
						)
					)
				)
		);

		DocumentReplacementResult result = await applier.ApplyAsync(
			[CreateTarget("first.txt", "before", "after"), CreateTarget("second.txt", "old", "new"), CreateTarget("third.txt", "a", "b")],
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.Applied, DocumentReplacementTargetOutcome.NotApplied, DocumentReplacementTargetOutcome.NotApplied],
			result.TargetResults.Select(target => target.Outcome)
		);

		Assert.AreSequenceEqual([Document("first.txt")], result.ChangedDocumentUris);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDelegateReportsACanceledMutationBeforeAnyChange_TheResultIsCanceled()
	{
		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(request, _) => Task.FromResult(Reached(new DocumentMutationResult(DocumentMutationOutcome.Canceled, request.Identity, null)))
		);

		DocumentReplacementResult result = await applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, result.TargetResults[0].Outcome);
		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDelegateThrowsTheOperationCanceledExceptionOfTheAppliersToken_ReportsCanceledWithTheExceptionAttached()
	{
		using var cancellation = new CancellationTokenSource();

		var thrown = new OperationCanceledException(cancellation.Token);

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(_, _) =>
			{
				cancellation.Cancel();
				return Task.FromException<DocumentReplacementAttemptResult>(thrown);
			}
		);

		DocumentReplacementResult result = await applier.ApplyAsync(
			[CreateTarget("first.txt", "before", "after"), CreateTarget("second.txt", "old", "new")],
			cancellation.Token
		);

		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
		Assert.AreSame(thrown, result.Failure?.Exception);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.NotApplied, DocumentReplacementTargetOutcome.NotApplied],
			result.TargetResults.Select(target => target.Outcome)
		);

		Assert.IsEmpty(result.Changes);
	}

	[TestMethod]
	public async Task ApplyAsync_AnOperationCanceledExceptionOfAnotherCanceledToken_Propagates()
	{
		using var other = new CancellationTokenSource();
		await other.CancelAsync();

		var applier = new DocumentReplacementApplier(
			new OptionsReader(),
			(_, _) => Task.FromException<DocumentReplacementAttemptResult>(new OperationCanceledException(other.Token))
		);

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			applier.ApplyAsync([CreateTarget("first.txt", "before", "after")], TestContext.CancellationToken)
		);
	}

	private static DocumentReplacementAttemptResult Reached(DocumentMutationResult result) => DocumentReplacementAttemptResult.Reached(result);

	private static DocumentReplacementTarget CreateTarget(
		string documentId,
		string beforeContent,
		string afterContent,
		TextFileFormat? beforeFileFormat = null,
		TextFileFormat? afterFileFormat = null
	)
	{
		var documentKey = new DocumentKey(Guid.NewGuid());

		return new DocumentReplacementTarget
		{
			Identity = new(documentKey, Document(documentId), 4),
			BeforeContent = beforeContent,
			AfterContent = afterContent,
			BeforeFileFormat = beforeFileFormat ?? TestSnapshots.FileFormat,
			AfterFileFormat = afterFileFormat ?? TestSnapshots.FileFormat,
		};
	}

	private static DocumentSnapshot CreateSnapshot(string content, long version, DocumentKey documentKey, string documentId) =>
		TestSnapshots.Create(document: documentId, content, version, documentKey);

	[TestMethod]
	public void ApplierOptions_Default_StopsAtTheFirstFailure()
	{
		Assert.IsFalse(DocumentReplacementApplierOptions.Default.ContinueOnFailure);
		Assert.IsTrue(new DocumentReplacementApplierOptions { ContinueOnFailure = true }.ContinueOnFailure);
	}

	private static DocumentReplacementApplier CreateApplier(
		Func<DocumentReplaceRequest, DocumentMutationResult> replace,
		DocumentStoreOptions? options = null,
		bool continueOnFailure = false
	)
	{
		// Each replacement completes after a yield, so the applier never depends on a replacement that completes synchronously.
		return new DocumentReplacementApplier(
			new OptionsReader(options),
			async (request, _) =>
			{
				await Task.Yield();
				return Reached(replace(request));
			},

			new DocumentReplacementApplierOptions { ContinueOnFailure = continueOnFailure }
		);
	}

	public required TestContext TestContext { get; set; }

	// Answers only the options, which is all the applier asks of the documents it replaces through.
	private sealed class OptionsReader(DocumentStoreOptions? options = null) : IDocumentReader
	{
		public DocumentStoreOptions Options => options ?? DocumentStoreOptions.Default;

		public IReadOnlyList<DocumentSnapshot> GetSnapshots() => [];

		public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath) => [];

		public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
		{
			snapshot = null;
			return false;
		}

		public bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
			throw new NotSupportedException();
	}
}
