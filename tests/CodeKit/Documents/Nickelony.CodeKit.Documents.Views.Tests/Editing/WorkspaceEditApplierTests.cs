using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class WorkspaceEditApplierTests
{
	private const string FirstText = "local value = 1\nprint(value)";
	private const string SecondText = "return value";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private static TextEdit Edit(int line, int startCharacter, int endCharacter, string newText) =>
		new(new TextPositionRange(new TextPosition(line, startCharacter), new TextPosition(line, endCharacter)), newText);

	// Renames "value" to "renamed" in both files.
	private static WorkspaceEdit Rename(TestHost host)
	{
		return new([
			new TextDocumentEdit(
				TestDocumentUris.Of(host.First),

				[
					Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed"),
					Edit(line: 1, startCharacter: 6, endCharacter: 11, newText: "renamed"),
				]
			),

			new TextDocumentEdit(TestDocumentUris.Of(host.Second), [Edit(line: 0, startCharacter: 7, endCharacter: 12, newText: "renamed")]),
		]);
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditOverTwoDocuments_UpdatesEveryViewOfBoth()
	{
		await using var host = new TestHost();

		TextView left = await host.AttachAsync(host.First, "left");
		TextView right = await host.AttachAsync(host.First, "right");
		TextView other = await host.AttachAsync(host.Second, "other");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.IsTrue(result.Plan.Succeeded);
		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.IsTrue(result.Succeeded);
		Assert.IsNull(result.Failure);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreSequenceEqual([host.First, host.Second], [.. result.Replacement!.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
		Assert.AreEqual("return renamed", host.ContentOf(host.Second));
		Assert.AreEqual("local renamed = 1\nprint(renamed)", left.Text);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", right.Text);
		Assert.AreEqual("return renamed", other.Text);
		Assert.IsFalse(left.HasPendingEdits || right.HasPendingEdits || other.HasPendingEdits);
	}

	[TestMethod]
	public async Task ApplyAsync_PublishesThePendingEditsBeforeThePlan_SoTheEditAddressesTheTypedText()
	{
		await using var host = new TestHost();
		TextView view = await host.AttachAsync(host.First, "typing");
		view.Type("local value = 2\nprint(value)");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
			]),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual("local value = 2\nprint(value)", result.Plan.Targets.Single().BeforeContent);
		Assert.AreEqual("local renamed = 2\nprint(value)", host.ContentOf(host.First));
		Assert.AreEqual("local renamed = 2\nprint(value)", view.Text);
	}

	[TestMethod]
	public async Task ApplyAsync_AFailedPlan_AppliesNothing()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),

				new TextDocumentEdit(
					TestDocumentUris.Of(host.Second),
					[new TextEdit(new TextPositionRange(new TextPosition(0, 5), new TextPosition(0, 2)), "x")]
				),
			]),

			TestContext.CancellationToken
		);

		Assert.IsFalse(result.Plan.Succeeded);
		Assert.AreEqual(WorkspaceEditApplyOutcome.PlanRefused, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Replacement);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(FirstText, first.Text);
	}

	[TestMethod]
	public async Task ApplyAsync_AViewThatCannotPublish_IsAPlanIssue_AndNothingApplies()
	{
		await using var host = new TestHost();
		var held = new FakeDocumentView("held");

		await host.Coordinator.OpenWithViewAsync(host.First, held, s_openOptions);
		held.HasPendingEdits = true;
		TextView other = await host.AttachAsync(host.Second, "other");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		WorkspaceEditPlanIssue issue = Assert.ContainsSingle(result.Plan.Issues);

		Assert.AreEqual(host.First, issue.DocumentUri.LocalPath);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.PendingEditsNotPublished, issue.Kind);
		Assert.AreEqual(WorkspaceEditApplyOutcome.PlanRefused, result.Outcome);
		Assert.IsNull(result.Replacement);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual(SecondText, other.Text);
	}

	[TestMethod]
	public async Task ApplyAsync_ALaterDocumentTheStoreRejects_KeepsTheEarlierChangeAndReportsBoth()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		// The user's typing reaches the second document while the first one is replaced, after the plan read it.
		first.OnReplaced = () => host.Type(host.Second, "return typed");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		DocumentReplacementResult replacement = result.Replacement!;
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, replacement.Outcome);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.Applied, DocumentReplacementTargetOutcome.NotApplied],
			replacement.TargetResults.Select(target => target.Outcome)
		);

		Assert.AreEqual(DocumentReplacementFailureCodes.TargetNotChanged, replacement.Failure?.Code);
		Assert.AreEqual(WorkspaceEditApplyOutcome.PartiallyApplied, result.Outcome);
		Assert.AreSame(replacement.Failure, result.Failure);
		Assert.AreSequenceEqual([host.First], [.. replacement.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
		Assert.AreEqual("return typed", host.ContentOf(host.Second));
	}

	// A cancellation before the plan reports what a cancellation before the first replacement does, beside a plan that names nothing to change.
	private static void AssertCanceledBeforeThePlan(WorkspaceEditApplyResult result)
	{
		Assert.AreEqual(WorkspaceEditApplyOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
		Assert.IsFalse(result.Succeeded);
		Assert.IsTrue(result.Plan.Succeeded);
		Assert.IsEmpty(result.Plan.Targets);
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Replacement?.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Replacement!.Failure?.Code);
		Assert.IsEmpty(result.Replacement.TargetResults);
		Assert.IsEmpty(result.Replacement.ChangedDocumentUris);
		Assert.IsEmpty(result.ViewSynchronization);
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledBeforeTheApply_ReportsCanceledAndChangesNothing()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		TextView first = await host.AttachAsync(host.First, "first");

		await host.AttachAsync(host.Second, "second");
		await cancellation.CancelAsync();

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), cancellation.Token);

		AssertCanceledBeforeThePlan(result);

		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual(FirstText, first.Text);
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledBeforeTheFirstOpen_ReportsCanceledAndOpensNothing()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), cancellation.Token);

		AssertCanceledBeforeThePlan(result);

		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.Second), out _));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledWhileADocumentPublishes_PublishesNoLaterDocumentAndReportsCanceled()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		TextView typing = await host.AttachAsync(host.First, "typing");
		TextView peer = await host.AttachAsync(host.First, "peer");
		TextView later = await host.AttachAsync(host.Second, "later");

		typing.Type("local value = 2\nprint(value)");
		later.Type("return typed");

		peer.OnReplaced = cancellation.Cancel;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), cancellation.Token);

		AssertCanceledBeforeThePlan(result);

		Assert.AreEqual("local value = 2\nprint(value)", host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.IsTrue(later.HasPendingEdits);
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledWhileTheLastDocumentPublishes_ReportsCanceledBeforeThePlan()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		TextView typing = await host.AttachAsync(host.First, "typing");
		TextView peer = await host.AttachAsync(host.First, "peer");

		typing.Type("local value = 2\nprint(value)");
		peer.OnReplaced = cancellation.Cancel;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
			]),

			cancellation.Token
		);

		AssertCanceledBeforeThePlan(result);
		Assert.AreEqual("local value = 2\nprint(value)", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledWhileThePlanReadsTheDocument_ReportsCanceledAndAppliesNoTarget()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		await host.AttachAsync(host.First, "first");

		int reads = 0;

		// The final check of the publication reads the snapshot first and the plan reads it second.
		host.Recorder.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.TryGetSnapshot) && ++reads == 2)
				cancellation.Cancel();
		};

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
			]),

			cancellation.Token
		);

		Assert.IsTrue(result.Plan.Succeeded);
		Assert.HasCount(1, result.Plan.Targets);
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Replacement?.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, Assert.ContainsSingle(result.Replacement!.TargetResults).Outcome);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledAfterTheLastPublicationCompleted_ReportsCanceledBeforeThePlan()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		await host.AttachAsync(host.First, "first");

		int dispatches = 0;

		// A publication dispatches twice, once to have the views publish and once for its final check, which returns its result although the
		// token is canceled right after it.
		host.AfterAction = () =>
		{
			if (++dispatches == 2)
				cancellation.Cancel();
		};

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
			]),

			cancellation.Token
		);

		Assert.IsTrue(cancellation.IsCancellationRequested);
		AssertCanceledBeforeThePlan(result);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledBetweenTwoDocuments_KeepsTheFirstAndReportsTheCancellation()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");
		first.OnReplaced = cancellation.Cancel;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), cancellation.Token);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Replacement?.Outcome);
		Assert.AreEqual(WorkspaceEditApplyOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Replacement!.Failure?.Code);
		Assert.AreSequenceEqual([host.First], [.. result.Replacement.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledAfterATextRunChangedADocument_IsPartiallyAppliedNotCanceled()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		TextView first = await host.AttachAsync(host.First, "first");
		first.OnReplaced = cancellation.Cancel;

		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		// The text run replaces the first document and cancels the token with it, so the delete never starts.
		WorkspaceEditApplyResult result = await applier.ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
				new DeleteFile(TestDocumentUris.Of(host.Second)),
			]),

			cancellation.Token
		);

		Assert.AreEqual(WorkspaceEditApplyOutcome.PartiallyApplied, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, result.Failure?.Code);
		Assert.AreEqual("local renamed = 1\nprint(value)", host.ContentOf(host.First));
		Assert.IsTrue(File.Exists(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AViewThatTypesAfterThePlan_KeepsItsTextAndItsDocumentIsNotReplaced()
	{
		await using var host = new TestHost();

		TextView first = await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		// The user types in the second document while the first one is replaced, after the plan read the second document.
		first.OnReplaced = () => second.Type("return typed");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		DocumentReplacementResult replacement = result.Replacement!;

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, replacement.Outcome);
		Assert.AreEqual(DocumentReplacementTargetOutcome.NotApplied, replacement.TargetResults[1].Outcome);
		Assert.AreEqual(DocumentViewOperationFailureCodes.ViewHoldsPendingEdits, replacement.TargetResults[1].Failure?.Code);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, result.ViewSynchronization[TestDocumentUris.Of(host.Second)].Outcome);
		Assert.AreEqual("second", Assert.ContainsSingle(result.ViewSynchronization[TestDocumentUris.Of(host.Second)].Issues).ViewId);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.ViewSynchronization[TestDocumentUris.Of(host.First)].Outcome);
		Assert.AreSequenceEqual([host.First], [.. replacement.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual("return typed", second.Text);
		Assert.IsTrue(second.HasPendingEdits);
	}

	[TestMethod]
	public async Task ApplyAsync_APublicationAfterTheDocumentPublishedAndBeforeThePlan_IsADocumentChangedIssue()
	{
		await using var host = new TestHost();

		TextView first = await host.AttachAsync(host.First, "first", publishDebounceDelay: TimeSpan.Zero);
		TextView typing = await host.AttachAsync(host.Second, "typing");
		TextView peer = await host.AttachAsync(host.Second, "peer");

		typing.Type("return value + 1");

		// The second document's publication refreshes its peer, and a publication of the first document lands then, after it published.
		peer.OnReplaced = () => first.Type("local value = 2\nprint(value)");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		WorkspaceEditPlanIssue issue = Assert.ContainsSingle(result.Plan.Issues);

		Assert.AreEqual(host.First, issue.DocumentUri.LocalPath);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentChanged, issue.Kind);
		Assert.IsNull(result.Replacement);
		Assert.AreEqual("local value = 2\nprint(value)", host.ContentOf(host.First));
		Assert.AreEqual("return value + 1", host.ContentOf(host.Second));
	}

	// Renames "value" in the first file only, with the version the language server states for that file.
	private static WorkspaceEdit RenameFirst(TestHost host, long? version)
	{
		return new([
			new TextDocumentEdit(
				TestDocumentUris.Of(host.First),

				[
					Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed"),
					Edit(line: 1, startCharacter: 6, endCharacter: 11, newText: "renamed"),
				]
			)
			{
				Version = version,
			},
		]);
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditThatStatesAnOlderVersionThanTheDocument_IsADocumentChangedIssue_AndNothingApplies()
	{
		await using var host = new TestHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		long statedVersion = host.VersionOf(host.First);

		// The user's typing reaches the first document after the language server computed the edit for its text.
		host.Type(host.First, "local value = 2\nprint(value)");

		var edit = new WorkspaceEdit([
			.. RenameFirst(host, statedVersion).DocumentEdits,

			new TextDocumentEdit(TestDocumentUris.Of(host.Second), [Edit(line: 0, startCharacter: 7, endCharacter: 12, newText: "renamed")])
			{
				Version = host.VersionOf(host.Second),
			},
		]);

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(edit, TestContext.CancellationToken);

		WorkspaceEditPlanIssue issue = Assert.ContainsSingle(result.Plan.Issues);

		Assert.AreEqual(host.First, issue.DocumentUri.LocalPath);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentChanged, issue.Kind);
		Assert.IsNull(result.Replacement);
		Assert.AreEqual("local value = 2\nprint(value)", host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditThatStatesTheVersionOfTheDocument_Applies()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			RenameFirst(host, host.VersionOf(host.First)),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditThatStatesTheVersionOfALostText_IsADocumentChangedIssue_UnlessTheCheckIsOff()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		// The language server computed the edit for a text whose host version the provider has lost.
		WorkspaceEdit edit = RenameFirst(host, version: TextDocumentEdit.UnknownVersion);

		WorkspaceEditApplyResult refused = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentChanged, Assert.ContainsSingle(refused.Plan.Issues).Kind);
		Assert.IsNull(refused.Replacement);
		Assert.AreEqual("local value = 1\nprint(value)", host.ContentOf(host.First));

		var unchecking = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { CheckDocumentVersions = false });
		WorkspaceEditApplyResult applied = await unchecking.ApplyAsync(edit, TestContext.CancellationToken);

		Assert.IsTrue(applied.Plan.Succeeded);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditThatStatesNoVersion_AppliesToTheTextTheDocumentHolds()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		host.Type(host.First, "local value = 2\nprint(value)");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			RenameFirst(host, version: null),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual("local renamed = 2\nprint(renamed)", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_WithTheVersionCheckOff_AppliesAnEditThatStatesAnOlderVersion()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		long statedVersion = host.VersionOf(host.First);
		host.Type(host.First, "local value = 2\nprint(value)");

		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { CheckDocumentVersions = false });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(RenameFirst(host, statedVersion), TestContext.CancellationToken);

		Assert.IsTrue(result.Plan.Succeeded);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual("local renamed = 2\nprint(renamed)", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_EntriesOfOneDocumentThatStateDifferentVersions_AreADocumentChangedIssue()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		long current = host.VersionOf(host.First);

		var edit = new WorkspaceEdit([
			new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")])
			{
				Version = current,
			},

			new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 1, startCharacter: 6, endCharacter: 11, newText: "renamed")])
			{
				Version = current - 1,
			},
		]);

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentChanged, Assert.ContainsSingle(result.Plan.Issues).Kind);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public void ApplierOptions_Default_ChecksTheVersionsAnEditStates()
	{
		Assert.IsTrue(WorkspaceEditApplierOptions.Default.CheckDocumentVersions);
		Assert.IsFalse((WorkspaceEditApplierOptions.Default with { CheckDocumentVersions = false }).CheckDocumentVersions);
	}

	[TestMethod]
	public async Task ApplyAsync_ACoordinatorStopWhileTheDocumentsPublish_ThrowsAndChangesNothing()
	{
		await using var host = new TestHost();

		TextView typing = await host.AttachAsync(host.First, "typing");
		TextView peer = await host.AttachAsync(host.First, "peer");

		await host.AttachAsync(host.Second, "second");
		typing.Type("local value = 2\nprint(value)");
		peer.OnReplaced = host.StopOutsideTheOperation;

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken)
		);

		Assert.AreEqual("local value = 2\nprint(value)", host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ACoordinatorStopBetweenTwoReplacements_KeepsTheFirstAndReportsACancellation()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");
		first.OnReplaced = host.StopOutsideTheOperation;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		DocumentReplacementResult replacement = result.Replacement!;

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, replacement.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, replacement.Failure?.Code);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.Applied, DocumentReplacementTargetOutcome.NotApplied],
			replacement.TargetResults.Select(target => target.Outcome)
		);

		Assert.IsEmpty(replacement.UnknownDocumentUris);
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ADispatcherThatRejectsTheSecondReplacement_KeepsTheFirstAndReportsACancellationWithTheFault()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");
		first.OnReplaced = () => host.FailBeforeRunning = true;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		DocumentReplacementResult replacement = result.Replacement!;
		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, replacement.Outcome);

		Assert.AreSequenceEqual(
			[DocumentReplacementTargetOutcome.Applied, DocumentReplacementTargetOutcome.NotApplied],
			replacement.TargetResults.Select(target => target.Outcome)
		);

		Assert.AreEqual(DocumentOperationFailureCodes.Canceled, replacement.Failure?.Code);
		Assert.IsInstanceOfType<InvalidOperationException>(replacement.Failure?.Exception?.InnerException);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ADispatcherThatFaultsAfterEachReplacement_ReportsEveryChangedDocumentAndItsViews()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");
		first.OnReplaced = () => host.FailAfterRunning = true;

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreSequenceEqual([host.First, host.Second], [.. result.Replacement!.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization[TestDocumentUris.Of(host.First)].Outcome);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.ViewSynchronization[TestDocumentUris.Of(host.Second)].Outcome);
		Assert.AreEqual("return renamed", host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AnOpenThatFails_IsADocumentNotTrackedIssueThatCarriesTheOpenResult()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");
		string missing = host.PathOf("missing.lua");

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions with { CreateIfMissing = false } }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
				new TextDocumentEdit(TestDocumentUris.Of(missing), [Edit(line: 0, startCharacter: 0, endCharacter: 0, newText: "x")]),
			]),

			TestContext.CancellationToken
		);

		WorkspaceEditPlanIssue issue = Assert.ContainsSingle(result.Plan.Issues);

		Assert.AreEqual(missing, issue.DocumentUri.LocalPath);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentNotTracked, issue.Kind);
		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.NotFound, issue.OpenResult?.Outcome);
		Assert.IsNull(result.Replacement);
		Assert.IsFalse(File.Exists(missing));
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_WithOpenOptions_OpensAnUntrackedDocumentAndChangesIt()
	{
		await using var host = new TestHost();
		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
		Assert.AreEqual("return renamed", host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_TheDocumentsItOpenedAndChanged_AreClosedOnceTheHostSavesThem()
	{
		await using var host = new TestHost();
		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);

		// The apply leaves the documents tracked with their changes unsaved, and no view shows them.
		IReadOnlyList<DocumentSnapshot> opened = host.Coordinator.Documents.GetSnapshots();

		Assert.HasCount(2, opened);
		Assert.IsEmpty(host.Coordinator.AttachedDocuments);

		foreach (DocumentSnapshot document in opened)
		{
			DocumentViewCoordinatorDocumentResult<DocumentCloseResult> refused = await host.Coordinator.CloseAsync(
				new DocumentCloseRequest(document.Identity),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentCloseOutcome.UnsavedChanges, refused.StoreResult?.Outcome);

			DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await host.Coordinator.SaveAsync(
				new DocumentSaveRequest(document.Identity, document.OnDiskStamp),
				TestContext.CancellationToken
			);

			DocumentViewCoordinatorDocumentResult<DocumentCloseResult> released = await host.Coordinator.CloseAsync(
				new DocumentCloseRequest(saveResult.StoreResult!.Snapshot!.Identity),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentCloseOutcome.Closed, released.StoreResult?.Outcome);
		}

		Assert.IsEmpty(host.Coordinator.Documents.GetSnapshots());
		Assert.AreEqual("local renamed = 1\nprint(renamed)", File.ReadAllText(host.First));
		Assert.AreEqual("return renamed", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AFailedPlanAfterTheOpens_LeavesCleanDocumentsTheHostCloses()
	{
		await using var host = new TestHost();
		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),

				new TextDocumentEdit(
					TestDocumentUris.Of(host.Second),
					[new TextEdit(new TextPositionRange(new TextPosition(0, 5), new TextPosition(0, 2)), "x")]
				),
			]),

			TestContext.CancellationToken
		);

		Assert.IsFalse(result.Plan.Succeeded);

		foreach (DocumentSnapshot document in host.Coordinator.Documents.GetSnapshots())
		{
			DocumentViewCoordinatorDocumentResult<DocumentCloseResult> released = await host.Coordinator.CloseAsync(
				new DocumentCloseRequest(document.Identity),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentCloseOutcome.Closed, released.StoreResult?.Outcome);
		}

		Assert.IsEmpty(host.Coordinator.Documents.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_ADocumentAViewShows_IsNotClosedBeforeTheViewDetaches()
	{
		await using var host = new TestHost();
		TextView view = await host.AttachAsync(host.First, "shown");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			new WorkspaceEdit([
				new TextDocumentEdit(TestDocumentUris.Of(host.First), [Edit(line: 0, startCharacter: 6, endCharacter: 11, newText: "renamed")]),
			]),

			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);

		DocumentSnapshot edited = host.Coordinator.AttachedDocuments.Single();

		DocumentViewCoordinatorDocumentResult<DocumentSaveResult> saveResult = await host.Coordinator.SaveAsync(
			new DocumentSaveRequest(edited.Identity, edited.OnDiskStamp),
			TestContext.CancellationToken
		);

		DocumentSnapshot saved = saveResult.StoreResult!.Snapshot!;

		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> blocked = await host.Coordinator.CloseAsync(
			new DocumentCloseRequest(saved.Identity),
			TestContext.CancellationToken
		);

		Assert.IsNull(blocked.StoreResult);
		Assert.AreSequenceEqual(["shown"], blocked.ViewSynchronization.Issues.Select(issue => issue.ViewId));

		host.Coordinator.DetachView(view);

		DocumentViewCoordinatorDocumentResult<DocumentCloseResult> released = await host.Coordinator.CloseAsync(
			new DocumentCloseRequest(saved.Identity),
			TestContext.CancellationToken
		);

		Assert.AreEqual(DocumentCloseOutcome.Closed, released.StoreResult?.Outcome);
	}

	[TestMethod]
	public async Task ApplyAsync_WithoutOpenOptions_AnUntrackedDocumentIsAPlanIssue()
	{
		await using var host = new TestHost();
		await host.AttachAsync(host.First, "first");

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(Rename(host), TestContext.CancellationToken);

		WorkspaceEditPlanIssue issue = Assert.ContainsSingle(result.Plan.Issues);

		Assert.AreEqual(host.Second, issue.DocumentUri.LocalPath);
		Assert.AreEqual(WorkspaceEditPlanIssueKind.DocumentNotTracked, issue.Kind);
		Assert.IsNull(result.Replacement);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_ContinueOnFailure_ReachesTheDocumentAfterARejectedOne()
	{
		await using var host = new TestHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");
		string third = host.PathOf("third.lua");
		File.WriteAllText(third, "return value");
		await host.AttachAsync(third, "third");
		first.OnReplaced = () => host.Type(host.Second, "return typed");

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { ReplacementOptions = new DocumentReplacementApplierOptions { ContinueOnFailure = true } }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(
			new WorkspaceEdit([
				.. Rename(host).DocumentEdits,
				new TextDocumentEdit(TestDocumentUris.Of(third), [Edit(line: 0, startCharacter: 7, endCharacter: 12, newText: "renamed")]),
			]),

			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual([host.First, third], [.. result.Replacement!.ChangedDocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreEqual("return renamed", host.ContentOf(third));
	}

	[TestMethod]
	public void Constructor_NullCoordinator_IsAnArgumentError() => Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceEditApplier(null!));

	[TestMethod]
	public void ApplierOptions_NullReplacement_IsAnArgumentError() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new WorkspaceEditApplierOptions { ReplacementOptions = null! });

	[TestMethod]
	public async Task ApplyAsync_NullEdit_IsAnArgumentError()
	{
		await using var host = new TestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new WorkspaceEditApplier(host.Coordinator).ApplyAsync(null!, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task ApplyAsync_SavingUnattachedDocuments_WritesOnlyTheChangedDocumentsThatNoViewShows()
	{
		await using var host = new TestHost();
		TextView shown = await host.AttachAsync(host.First, "shown");

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual(2, result.Replacement!.ChangedDocumentUris.Count);

		// The document a view shows keeps its change unsaved, and the other one reached its file.
		Assert.AreEqual("local renamed = 1\nprint(renamed)", shown.Text);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("return renamed", File.ReadAllText(host.Second));

		DocumentSnapshot saveResult = result.SavedDocuments.Single();

		Assert.AreEqual(host.Second, saveResult.DocumentUri.LocalPath);
		Assert.IsFalse(saveResult.IsDirty);
		Assert.IsEmpty(result.FailedSaves);
	}

	[TestMethod]
	public async Task ApplyAsync_ByDefault_SavesNothingAndListsNoSavedDocument()
	{
		await using var host = new TestHost();
		var applier = new WorkspaceEditApplier(host.Coordinator, new WorkspaceEditApplierOptions { OpenOptions = s_openOptions });

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.IsEmpty(result.SavedDocuments);
		Assert.IsEmpty(result.FailedSaves);
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ASaveThatFails_IsReportedWithoutUndoingTheOtherReplacements()
	{
		await using var host = new TestHost();

		File.SetAttributes(host.Second, FileAttributes.ReadOnly);

		try
		{
			var applier = new WorkspaceEditApplier(
				host.Coordinator,
				new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
			);

			WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

			Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);

			// Both replacements stay in the store, the first document reached its file, and the second is reported with its failure.
			Assert.AreEqual("local renamed = 1\nprint(renamed)", host.ContentOf(host.First));
			Assert.AreEqual("return renamed", host.ContentOf(host.Second));
			Assert.AreEqual("local renamed = 1\nprint(renamed)", File.ReadAllText(host.First));
			Assert.AreEqual(host.First, result.SavedDocuments.Single().DocumentUri.LocalPath);

			DocumentSaveResult failed = result.FailedSaves[TestDocumentUris.Of(host.Second)];

			Assert.AreNotEqual(DocumentSaveOutcome.Saved, failed.Outcome);
			Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		}
		finally
		{
			File.SetAttributes(host.Second, FileAttributes.Normal);
		}
	}

	[TestMethod]
	public async Task ApplyAsync_APartiallyAppliedEdit_SavesNoDocument()
	{
		await using var host = new TestHost();

		// The second document is shown in a view, and the first one is opened by the apply and shown by none.
		await host.AttachAsync(host.Second, "second");

		int replaces = 0;

		// The user types in the second document after the plan, while the first one is replaced, so the replacement of the second one is refused.
		host.Recorder.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.Replace) && ++replaces == 1)
				host.Type(host.Second, "return typed");
		};

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.PartiallyApplied, result.Replacement?.Outcome);
		Assert.IsEmpty(result.SavedDocuments, "A half-applied edit is not written to disk.");
		Assert.IsEmpty(result.FailedSaves);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));

		// The replaced document that no view shows is reported for the host to save or discard, and the apply opened it.
		DocumentSnapshot notSaved = Assert.ContainsSingle(result.NotSavedDocuments);

		Assert.AreEqual(host.First, notSaved.DocumentUri.LocalPath);
		Assert.IsTrue(notSaved.IsDirty);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.OpenedDocuments).LocalPath);
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledAfterTheLastReplacement_ReportsTheChangedDocumentsAsNotSaved()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		// The view of the second document cancels while the second replacement refreshes it, after the replacement reached the store.
		TextView second = await host.AttachAsync(host.Second, "second");
		second.OnReplaced = cancellation.Cancel;

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), cancellation.Token);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.IsEmpty(result.SavedDocuments);
		Assert.IsEmpty(result.FailedSaves);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.NotSavedDocuments).DocumentUri.LocalPath);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First), "The file of the replaced document keeps its text.");
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledDuringTheSaves_ReportsTheRemainingDocumentsAsFailedSavesAndKeepsTheSaved()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		int saves = 0;

		host.Recorder.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.SaveAsync) && ++saves == 2)
				cancellation.Cancel();
		};

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), cancellation.Token);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.SavedDocuments).DocumentUri.LocalPath);
		Assert.AreEqual(DocumentSaveOutcome.Canceled, result.FailedSaves[TestDocumentUris.Of(host.Second)].Outcome);
		Assert.IsEmpty(result.NotSavedDocuments);
		Assert.AreEqual("local renamed = 1\nprint(renamed)", File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ListsOnlyTheDocumentsItOpened()
	{
		await using var host = new TestHost();

		// The store tracks the first document before the apply, so only the second one is the apply's to open.
		DocumentViewCoordinatorOpenResult opened = await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken);

		Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.AreEqual(host.Second, Assert.ContainsSingle(result.OpenedDocuments).LocalPath);
		Assert.HasCount(2, result.SavedDocuments);
	}

	private static WorkspaceEditApplier ClosingApplier(TestHost host, bool saves = true) =>
		new(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = saves, CloseSavedOpenedDocuments = true }
		);

	[TestMethod]
	public async Task ApplyAsync_CloseSavedOpenedDocuments_ClosesTheDocumentsItOpenedAndSaved()
	{
		await using var host = new TestHost();

		WorkspaceEditApplyResult result = await ClosingApplier(host).ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.HasCount(2, result.SavedDocuments);
		Assert.HasCount(2, result.OpenedDocuments);
		Assert.IsEmpty(result.NotClosedDocuments);
		Assert.IsEmpty(host.Coordinator.Documents.GetSnapshots());
		Assert.AreEqual("local renamed = 1\nprint(renamed)", File.ReadAllText(host.First));
		Assert.AreEqual("return renamed", File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ByDefault_LeavesTheDocumentsItOpenedAndSavedTracked()
	{
		await using var host = new TestHost();

		var applier = new WorkspaceEditApplier(
			host.Coordinator,
			new WorkspaceEditApplierOptions { OpenOptions = s_openOptions, SaveUnattachedDocuments = true }
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.HasCount(2, result.SavedDocuments);
		Assert.IsEmpty(result.NotClosedDocuments);
		Assert.HasCount(2, host.Coordinator.Documents.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_CloseSavedOpenedDocuments_WithoutTheSaveOption_ClosesNothing()
	{
		await using var host = new TestHost();

		WorkspaceEditApplyResult result = await ClosingApplier(host, saves: false).ApplyAsync(Rename(host), TestContext.CancellationToken);

		// Nothing was saved, so the documents hold unsaved text that a close would refuse to drop.
		Assert.IsEmpty(result.SavedDocuments);
		Assert.IsEmpty(result.NotClosedDocuments);
		Assert.HasCount(2, host.Coordinator.Documents.GetSnapshots());
	}

	[TestMethod]
	public async Task ApplyAsync_CloseSavedOpenedDocuments_KeepsTheDocumentsItDidNotOpen()
	{
		await using var host = new TestHost();

		// The store tracks the first document before the apply, and a view shows the second one.
		await host.Coordinator.OpenAsync(host.First, s_openOptions, TestContext.CancellationToken);
		TextView shown = await host.AttachAsync(host.Second, "shown");

		WorkspaceEditApplyResult result = await ClosingApplier(host).ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.IsEmpty(result.OpenedDocuments);
		Assert.IsEmpty(result.NotClosedDocuments);
		Assert.HasCount(2, host.Coordinator.Documents.GetSnapshots());
		Assert.AreEqual("return renamed", shown.Text);
	}

	[TestMethod]
	public async Task ApplyAsync_CloseSavedOpenedDocuments_ListsACloseThatDidNotHappen()
	{
		await using var host = new TestHost();

		// Another writer changes the first document between its save and its close, so the close addresses an older version.
		host.Recorder.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.Close))
			{
				host.Recorder.OnMember = null;
				host.Type(host.First, "typed");
			}
		};

		WorkspaceEditApplyResult result = await ClosingApplier(host).ApplyAsync(Rename(host), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.NotClosedDocuments).LocalPath);
		Assert.AreEqual("typed", host.ContentOf(host.First));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.Second), out _));
	}

	[TestMethod]
	public async Task ApplyAsync_CloseSavedOpenedDocuments_ATokenCanceledDuringTheSaves_ListsTheSavedDocumentAsNotClosed()
	{
		await using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		int saves = 0;

		host.Recorder.OnMember = member =>
		{
			if (member == nameof(IDocumentStore.SaveAsync) && ++saves == 2)
				cancellation.Cancel();
		};

		WorkspaceEditApplyResult result = await ClosingApplier(host).ApplyAsync(Rename(host), cancellation.Token);

		// The close reports the canceled token as a close that did not happen, and never throws for it.
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.SavedDocuments).DocumentUri.LocalPath);
		Assert.AreEqual(host.First, Assert.ContainsSingle(result.NotClosedDocuments).LocalPath);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
	}

	// Two Lua files and a coordinator whose dispatcher runs each action inline on the calling thread.
	private sealed class TestHost : IAsyncDisposable
	{
		private readonly TemporaryFolder _directory = new();

		internal TestHost()
		{
			First = PathOf("first.lua");
			Second = PathOf("second.lua");

			File.WriteAllText(First, FirstText);
			File.WriteAllText(Second, SecondText);

			Store = new DocumentStore(new LocalDocumentFileSystem());
			Recorder = new RecordingDocumentStore(Store);
			Coordinator = new DocumentViewCoordinator(Recorder, new ScriptedUiDispatcher(Dispatch));
		}

		// Whether the coordinator's dispatcher rejects each action before it runs it.
		internal bool FailBeforeRunning { get; set; }

		// Whether the coordinator's dispatcher faults after it ran each action.
		internal bool FailAfterRunning { get; set; }

		// Runs after the coordinator's dispatcher ran each action.
		internal Action? AfterAction { get; set; }

		internal static ScriptedUiDispatcher Dispatcher { get; } =
			new(action =>
			{
				action();
				return Task.CompletedTask;
			});

		internal string First { get; }

		internal string Second { get; }

		internal DocumentStore Store { get; }

		// The store that the coordinator reaches, which reports each member it serves.
		internal RecordingDocumentStore Recorder { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal string PathOf(string name) => _directory.GetFilePath(name);

		private Task Dispatch(Action action)
		{
			if (FailBeforeRunning)
				throw new InvalidOperationException("The dispatcher rejected the action.");

			action();
			AfterAction?.Invoke();

			return FailAfterRunning
				? Task.FromException(new InvalidOperationException("The dispatcher faulted after the action."))
				: Task.CompletedTask;
		}

		internal async Task<TextView> AttachAsync(string path, string viewId, TimeSpan? publishDebounceDelay = null)
		{
			var view = new TextView(viewId, publishDebounceDelay);
			DocumentViewCoordinatorOpenResult opened = await Coordinator.OpenWithViewAsync(path, view, s_openOptions);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);
			return view;
		}

		internal string ContentOf(string path)
		{
			return Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
				? snapshot.Content
				: throw new AssertFailedException($"{path} is not open.");
		}

		internal long VersionOf(string path)
		{
			return Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
				? snapshot.Version
				: throw new AssertFailedException($"{path} is not open.");
		}

		// Changes a document in the store directly, as a publication of another view does.
		internal void Type(string path, string text)
		{
			Assert.IsTrue(Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot));

			Assert.AreEqual(
				DocumentMutationOutcome.Changed,
				Store.Replace(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)).Outcome
			);
		}

		// Starts the stop in a flow outside the running operation, because a stop from inside it would wait for that operation, and returns once
		// the coordinator admits no new operation.
		internal void StopOutsideTheOperation()
		{
			using var started = new ManualResetEventSlim();

			using (ExecutionContext.SuppressFlow())
			{
				_ = Task.Run(() =>
				{
					Task stop = Coordinator.StopAsync();
					started.Set();

					return stop;
				});
			}

			started.Wait();
		}

		public async ValueTask DisposeAsync()
		{
			FailBeforeRunning = false;
			FailAfterRunning = false;
			AfterAction = null;

			await Coordinator.DisposeAsync();
			await Store.DisposeAsync();

			_directory.Dispose();
		}
	}

	// An editor view over a string; OnReplaced runs after each replacement the coordinator makes, inside the coordinator's operation. Without a
	// publish delay it publishes only when the coordinator asks; with TimeSpan.Zero it publishes each change at once.
	private sealed class TextView(string viewId, TimeSpan? publishDebounceDelay = null) : DocumentTextViewBase(viewId, TestHost.Dispatcher, publishDebounceDelay)
	{
		public string Text { get; private set; } = string.Empty;

		public Action? OnReplaced { get; set; }

		protected override bool IsReadOnly { get; set; }

		public void Type(string text)
		{
			Text = text;
			HandleTextChanged();
		}

		protected override string ReadText() => Text;

		protected override void ReplaceText(string text)
		{
			Text = text;
			HandleTextChanged();
			OnReplaced?.Invoke();
		}
	}
}
