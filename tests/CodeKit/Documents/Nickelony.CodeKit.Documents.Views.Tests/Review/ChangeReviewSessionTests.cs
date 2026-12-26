using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class ChangeReviewSessionTests
{
	// Two changes far enough apart to be two hunks.
	private const string FirstText = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n";
	private const string FirstProposal = "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n";
	private const string SecondText = "alpha\nbeta\n";
	private const string SecondProposal = "alpha\nbeta\ngamma\n";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task StartAsync_DiffsEachProposalAgainstTheTextOfItsDocument()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		Assert.HasCount(2, session.Documents);
		Assert.HasCount(2, session.Documents[0].Diff.Hunks);
		Assert.HasCount(1, session.Documents[1].Diff.Hunks);
		Assert.AreEqual(FirstText, session.Documents[0].BeforeText);
		Assert.AreEqual(FirstProposal, session.Documents[0].AfterText);
		Assert.IsFalse(session.IsResolved);
	}

	[TestMethod]
	public async Task StartAsync_ADocumentTheStoreDoesNotTrack_ReportsDocumentNotTracked()
	{
		await using var host = new ReviewHost();

		ChangeReviewStartResult result = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewStartOutcome.DocumentNotTracked, result.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), result.DocumentUri);
		Assert.IsNull(result.Session);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public async Task StartAsync_ADocumentNamedTwice_Throws()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		ChangeProposal proposal = new(TestDocumentUris.Of(host.First), FirstProposal);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			ChangeReviewSession.StartAsync(host.Coordinator, [proposal, proposal], TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StartAsync_AViewThatCannotPublish_ReportsBlocked()
	{
		await using var host = new ReviewHost();
		var held = new FakeDocumentView("held");

		await host.Coordinator.OpenWithViewAsync(host.First, held, s_openOptions);
		held.HasPendingEdits = true;

		ChangeReviewStartResult result = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewStartOutcome.Blocked, result.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), result.DocumentUri);
		Assert.IsNull(result.Session);
	}

	[TestMethod]
	public async Task AcceptHunkAsync_ReplacesTheDocumentWithThatHunkOnly_AndEveryViewFollows()
	{
		await using var host = new ReviewHost();

		TextView left = await host.AttachAsync(host.First, "left");
		TextView right = await host.AttachAsync(host.First, "right");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DiffHunk first = session.Documents[0].Diff.Hunks[0];

		ChangeReviewResult result = await session.AcceptHunkAsync(TestDocumentUris.Of(host.First), first, TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));
		Assert.AreEqual(host.ContentOf(host.First), left.Text);
		Assert.AreEqual(host.ContentOf(host.First), right.Text);
		Assert.AreEqual(1, left.ReplaceCount, "A hunk is one replacement of the view, so one undo step.");
		Assert.HasCount(1, session.Documents[0].Diff.Hunks);
		Assert.AreEqual(1, session.Documents[0].AcceptedHunkCount);
		Assert.AreEqual(0, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task RejectHunkAsync_LeavesTheDocumentAloneAndDropsTheHunkFromTheProposal()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DiffHunk last = session.Documents[0].Diff.Hunks[1];

		ChangeReviewResult result = await session.RejectHunkAsync(TestDocumentUris.Of(host.First), last, TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(0, view.ReplaceCount);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", session.Documents[0].AfterText);
		Assert.HasCount(1, session.Documents[0].Diff.Hunks);
		Assert.AreEqual(1, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task AcceptingOneHunkAndRejectingAnother_OverTwoFiles_SettlesTheReview()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		DocumentUri first = TestDocumentUris.Of(host.First);
		DocumentUri second = TestDocumentUris.Of(host.Second);

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptHunkAsync(first, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Outcome
		);

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.RejectHunkAsync(first, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Outcome
		);

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptHunkAsync(second, session.Documents[1].Diff.Hunks[0], TestContext.CancellationToken)).Outcome
		);

		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task RestoreAsync_RestoresBothFilesByteForByte()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		Assert.IsTrue((await session.AcceptAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
		Assert.IsTrue(session.IsResolved);

		ChangeReviewResult reverted = await session.RestoreAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, reverted.Outcome);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual(SecondText, second.Text);
		Assert.IsFalse(session.IsResolved, "The accepted hunks are pending again.");
		Assert.AreEqual(0, session.Documents[0].AcceptedHunkCount);
	}

	[TestMethod]
	public async Task AcceptAllAsync_ReplacesEachDocumentOnceWithItsProposal()
	{
		await using var host = new ReviewHost();

		TextView first = await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		ChangeReviewResult result = await session.AcceptAllAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, first.ReplaceCount);
		Assert.AreEqual(1, second.ReplaceCount);
		Assert.AreEqual(FirstProposal, first.Text);
		Assert.AreEqual(2, session.Documents[0].AcceptedHunkCount);
	}

	[TestMethod]
	public async Task RejectAllAsync_ChangesNoDocument()
	{
		await using var host = new ReviewHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		ChangeReviewResult result = await session.RejectAllAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual(0, first.ReplaceCount);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual(2, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task AcceptHunkAsync_ADocumentTheUserTypedIn_IsDiffedAgainAndNothingApplies()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DiffHunk first = session.Documents[0].Diff.Hunks[0];
		string typed = "one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT and more\n";

		view.Type(typed);

		ChangeReviewResult result = await session.AcceptHunkAsync(TestDocumentUris.Of(host.First), first, TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, result.Outcome);
		Assert.AreEqual(typed, host.ContentOf(host.First), "The proposal was not applied over the typed text.");
		Assert.AreEqual(typed, session.Documents[0].CurrentText);
		Assert.AreEqual(typed, session.Documents[0].InitialText);
		Assert.AreEqual(0, view.ReplaceCount);

		// The hunks now describe the typed text, so the next accept lands on it.
		DiffHunk again = session.Documents[0].Diff.Hunks[0];

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptHunkAsync(TestDocumentUris.Of(host.First), again, TestContext.CancellationToken)).Outcome
		);

		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT and more\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task RestoreAsync_ADocumentChangedAfterTheAcceptance_KeepsTheTypedText()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		Assert.IsTrue((await session.AcceptAllAsync(TestContext.CancellationToken)).Succeeded);

		view.Type(FirstProposal + "typed\n");

		ChangeReviewResult result = await session.RestoreAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, result.Outcome);
		Assert.AreEqual(FirstProposal + "typed\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task RefreshAsync_ATextChangedOutsideTheReview_IsRebased_AndAnUnchangedTextIsNot()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		host.Type(host.First, "zero\n" + FirstText);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("zero\n" + FirstText, session.Documents[0].CurrentText);
		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task ReviewedDocumentChanged_IsRaisedForAnOutsideChange_AndNotForAnAcceptance()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "first", publishDebounceDelay: TimeSpan.Zero);

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		var raised = new List<DocumentUri>();

		EventHandler<ReviewedDocumentChangedEventArgs> handler = (_, e) => raised.Add(e.DocumentUri);

		session.ReviewedDocumentChanged += handler;

		await session.AcceptHunkAsync(TestDocumentUris.Of(host.First), session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken);

		Assert.IsEmpty(raised);

		view.Type("zero\n" + FirstText);

		Assert.AreEqual(TestDocumentUris.Of(host.First), Assert.ContainsSingle(raised));
	}

	[TestMethod]
	public async Task AcceptHunkAsync_AHunkThatIsNotPending_ReportsHunkNotFound()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DiffHunk first = session.Documents[0].Diff.Hunks[0];
		DocumentUri uri = TestDocumentUris.Of(host.First);

		await session.AcceptHunkAsync(uri, first, TestContext.CancellationToken);

		ChangeReviewResult again = await session.AcceptHunkAsync(uri, first, TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.HunkNotFound, again.Outcome);

		Assert.AreEqual(
			ChangeReviewOutcome.DocumentNotFound,
			(await session.AcceptHunkAsync(TestDocumentUris.Of(host.Second), first, TestContext.CancellationToken)).Outcome
		);
	}

	[TestMethod]
	public async Task AcceptHunkAsync_AViewThatHoldsEditsItCannotPublish_IsBlocked()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		var held = new FakeDocumentView("held");

		await host.Coordinator.AttachViewAsync(TestDocumentUris.Of(host.First), held);
		held.HasPendingEdits = true;

		ChangeReviewResult result = await session.AcceptHunkAsync(
			TestDocumentUris.Of(host.First),
			session.Documents[0].Diff.Hunks[0],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewOutcome.Blocked, result.Outcome);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptHunkAsync_ACanceledToken_ReportsCanceledAndChangesNothing()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		ChangeReviewResult result = await session.AcceptHunkAsync(
			TestDocumentUris.Of(host.First),
			session.Documents[0].Diff.Hunks[0],
			cancellation.Token
		);

		Assert.AreEqual(ChangeReviewOutcome.Canceled, result.Outcome);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptAllAsync_WhileAFileOperationHoldsTheDocument_FailsAndNamesTheBusyStore()
	{
		using var temp = new TemporaryFolder();
		string path = temp.GetFilePath("held.txt");

		File.WriteAllText(path, FirstText);

		var fileSystem = new GatedDocumentFileSystem(new LocalDocumentFileSystem());

		await using var store = new DocumentStore(fileSystem);
		await using var coordinator = new DocumentViewCoordinator(store, ReviewHost.Dispatcher);

		await coordinator.OpenWithViewAsync(path, new TextView("held", publishDebounceDelay: null), s_openOptions, TestContext.CancellationToken);

		Assert.IsTrue(store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? opened));

		ChangeReviewStartResult started = await ChangeReviewSession.StartAsync(
			coordinator,
			[new ChangeProposal(TestDocumentUris.Of(path), FirstProposal)],
			TestContext.CancellationToken
		);

		using ChangeReviewSession session = started.Session ?? throw new AssertFailedException($"The review did not start: {started.Outcome}.");

		// The gate keeps a delete of the file in flight, and the store refuses a replacement of a document that a delete holds.
		Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> deleting = coordinator.DeleteAsync(
			new DocumentDeleteRequest(opened.Identity, opened.OnDiskStamp),
			TestContext.CancellationToken
		);

		await fileSystem.DeleteEntered;

		ChangeReviewResult result = await session.AcceptAllAsync(TestContext.CancellationToken);

		fileSystem.ReleaseDelete();
		await deleting;

		// A busy store is transient, and the result says so instead of reading as a refusal.
		Assert.AreEqual(ChangeReviewOutcome.Failed, result.Outcome);
		Assert.AreEqual(DocumentMutationOutcome.OperationInProgress, result.StoreOutcome);
		Assert.IsFalse(result.Succeeded);
	}

	[TestMethod]
	public void StoreOutcome_OfAResultThatNeverReachedTheStore_IsNull()
	{
		Assert.IsNull(new ChangeReviewResult(ChangeReviewOutcome.Completed).StoreOutcome);
		Assert.IsNull(new ChangeReviewResult(ChangeReviewOutcome.Failed).StoreOutcome);
	}

	[TestMethod]
	public async Task AcceptHunkAsync_AfterDispose_Throws()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);
		DiffHunk hunk = session.Documents[0].Diff.Hunks[0];

		session.Dispose();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
			session.AcceptHunkAsync(TestDocumentUris.Of(host.First), hunk, TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task StartAppliedAsync_DiffsTheBeforeTextAgainstTheTextTheDocumentHoldsNow()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		ChangeReviewDocument document = Assert.ContainsSingle(session.Documents);

		Assert.IsTrue(document.IsApplied);
		Assert.AreEqual(FirstText, document.BeforeText);
		Assert.AreEqual(FirstProposal, document.AfterText);
		Assert.AreEqual(FirstProposal, document.CurrentText);
		Assert.HasCount(2, document.Diff.Hunks);
		Assert.IsFalse(session.IsResolved);
	}

	[TestMethod]
	public async Task StartAppliedAsync_ATextThatDidNotChange_IsResolvedAtOnce()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		Assert.IsTrue(session.IsResolved);
	}

	[TestMethod]
	public async Task StartAppliedAsync_ADocumentTheStoreDoesNotTrack_ReportsDocumentNotTracked()
	{
		await using var host = new ReviewHost();

		ChangeReviewStartResult result = await ChangeReviewSession.StartAppliedAsync(
			host.Coordinator,
			[new AppliedChange(TestDocumentUris.Of(host.First), FirstText)],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewStartOutcome.DocumentNotTracked, result.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), result.DocumentUri);
		Assert.IsNull(result.Session);
	}

	[TestMethod]
	public async Task AcceptHunkAsync_OnAnAppliedChange_KeepsTheHunkAndLeavesTheDocumentAlone()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");
		await host.ApplyAsync(host.First, FirstProposal);
		view.ReplaceCount = 0;

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		ChangeReviewResult result = await session.AcceptHunkAsync(
			TestDocumentUris.Of(host.First),
			session.Documents[0].Diff.Hunks[0],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.AreEqual(0, view.ReplaceCount);
		Assert.HasCount(1, session.Documents[0].Diff.Hunks);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", session.Documents[0].BeforeText);
		Assert.AreEqual(1, session.Documents[0].AcceptedHunkCount);
		Assert.AreEqual(0, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task RejectHunkAsync_OnAnAppliedChange_GivesTheDocumentTheEarlierLines_InOneUndoStep_AndEveryViewFollows()
	{
		await using var host = new ReviewHost();

		TextView left = await host.AttachAsync(host.First, "left");
		TextView right = await host.AttachAsync(host.First, "right");

		await host.ApplyAsync(host.First, FirstProposal);
		left.ReplaceCount = 0;

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		ChangeReviewResult result = await session.RejectHunkAsync(
			TestDocumentUris.Of(host.First),
			session.Documents[0].Diff.Hunks[0],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual("one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT\n", host.ContentOf(host.First));
		Assert.AreEqual(host.ContentOf(host.First), left.Text);
		Assert.AreEqual(host.ContentOf(host.First), right.Text);
		Assert.AreEqual(1, left.ReplaceCount, "A rejected hunk is one replacement of the view, so one undo step.");
		Assert.HasCount(1, session.Documents[0].Diff.Hunks);
		Assert.AreEqual(1, session.Documents[0].RejectedHunkCount);
		Assert.AreEqual(session.Documents[0].CurrentText, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task SettlingEveryHunkOfAnAppliedChange_KeepingOneAndRejectingTheOther_ResolvesTheReview()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		Assert.IsTrue((await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue((await session.RejectHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Succeeded);

		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptAllAsync_OnAnAppliedChange_ChangesNoDocument()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "first");
		await host.ApplyAsync(host.First, FirstProposal);
		view.ReplaceCount = 0;

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		Assert.IsTrue((await session.AcceptAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual(0, view.ReplaceCount);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.AreEqual(2, session.Documents[0].AcceptedHunkCount);
	}

	[TestMethod]
	public async Task RejectAllAsync_OnAnAppliedChange_RestoresTheBeforeTextInOneReplacement()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "first");
		await host.ApplyAsync(host.First, FirstProposal);
		view.ReplaceCount = 0;

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		Assert.IsTrue((await session.RejectAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual(1, view.ReplaceCount);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(2, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task RejectAllAsync_OfTheFirstLineOfAnEmptyFile_LeavesTheDocumentClean()
	{
		await using var host = new ReviewHost();
		await File.WriteAllTextAsync(host.First, string.Empty, TestContext.CancellationToken);
		TextView view = await host.AttachAsync(host.First, "view", TimeSpan.Zero);
		view.Type("one\n");

		ChangeReviewStartResult started = await ChangeReviewSession.StartAppliedAsync(
			host.Coordinator,
			[new AppliedChange(TestDocumentUris.Of(host.First), string.Empty)],
			TestContext.CancellationToken
		);

		using ChangeReviewSession session = started.Session!;

		Assert.IsTrue((await session.RejectAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out DocumentSnapshot? rejected));
		Assert.AreEqual(string.Empty, rejected.Content);
		Assert.IsFalse(rejected.IsDirty, "The file holds the same text.");
	}

	[TestMethod]
	public async Task AcceptAllAsync_OfTheFirstLineOfAnEmptyFile_LeavesTheDocumentCleanWhenLaterTypingIsTakenBack()
	{
		await using var host = new ReviewHost();
		await File.WriteAllTextAsync(host.First, string.Empty, TestContext.CancellationToken);
		TextView view = await host.AttachAsync(host.First, "view", TimeSpan.Zero);

		ChangeReviewStartResult started = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), "one\n")],
			TestContext.CancellationToken
		);

		using ChangeReviewSession session = started.Session!;

		Assert.IsTrue((await session.AcceptAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out DocumentSnapshot? accepted));
		_ = await host.Coordinator.SaveAsync(new DocumentSaveRequest(accepted.Identity, accepted.OnDiskStamp), TestContext.CancellationToken);

		view.Type("one\ntwo\n");
		view.Type("one\n");

		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out DocumentSnapshot? typed));
		Assert.AreEqual("one\n", typed.Content);
		Assert.IsFalse(typed.IsDirty, "The file holds the same text.");
	}

	[TestMethod]
	public async Task RestoreAsync_OnAnAppliedChange_BringsTheRejectedHunksBack_AndKeepsTheAcceptedOnes()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		Assert.IsTrue((await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Succeeded);
		Assert.IsTrue((await session.RejectHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Succeeded);

		ChangeReviewResult restored = await session.RestoreAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, restored.Outcome);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.HasCount(1, session.Documents[0].Diff.Hunks, "The rejected hunk is pending again, and the accepted one stays settled.");
		Assert.AreEqual(1, session.Documents[0].AcceptedHunkCount);
		Assert.AreEqual(0, session.Documents[0].RejectedHunkCount);
	}

	[TestMethod]
	public async Task RejectHunkAsync_OnAnAppliedChangeOfADocumentTheUserTypedIn_IsDiffedAgainAndNothingIsReverted()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		DiffHunk first = session.Documents[0].Diff.Hunks[0];
		string typed = FirstProposal + "typed\n";

		view.Type(typed);
		view.ReplaceCount = 0;

		ChangeReviewResult result = await session.RejectHunkAsync(TestDocumentUris.Of(host.First), first, TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, result.Outcome);
		Assert.AreEqual(typed, host.ContentOf(host.First));
		Assert.AreEqual(FirstText + "typed\n", session.Documents[0].BeforeText, "The earlier text takes the typed line, so no hunk reverts it.");
		Assert.AreEqual(typed, session.Documents[0].AfterText);
		Assert.HasCount(2, session.Documents[0].Diff.Hunks);
		Assert.AreEqual(0, view.ReplaceCount);
	}

	[TestMethod]
	public async Task DocumentsChanged_IsRaisedForAnActionThatChangedTheDocuments_AndNotForOneThatChangedNothing()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		int raised = 0;

		session.DocumentsChanged += (_, _) => raised++;

		DocumentUri uri = TestDocumentUris.Of(host.First);

		Assert.IsTrue((await session.RefreshAsync(TestContext.CancellationToken)).Succeeded);
		Assert.AreEqual(0, raised);

		DiffHunk first = session.Documents[0].Diff.Hunks[0];

		Assert.IsTrue((await session.AcceptHunkAsync(uri, first, TestContext.CancellationToken)).Succeeded);
		Assert.AreEqual(1, raised);

		Assert.AreEqual(ChangeReviewOutcome.HunkNotFound, (await session.AcceptHunkAsync(uri, first, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task AcceptAllAsync_AfterTypingOnALineTheProposalLeavesAlone_KeepsTheTypedLine()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		view.Type("one\ntwo\nthree\nfour\nMY LINE\nfive\nsix\nseven\neight\n");

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.HasCount(2, session.Documents[0].Diff.Hunks, "The typed line is no hunk of the proposal.");

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.AcceptAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nMY LINE\nfive\nsix\nseven\nEIGHT\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptHunkAsync_AfterTypingOnALineTheProposalLeavesAlone_AppliesTheHunkToTheTypedText()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		view.Type("typed\n" + FirstText);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Outcome
		);

		Assert.AreEqual("typed\nONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RejectAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("typed\nONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptAllAsync_AfterTypingOverALineTheProposalChanges_KeepsTheTypedLineAndAddsTheProposedOneAfterIt()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		view.Type("one\ntwo\nthree\nfour\nfive\nsix\nseven\neight typed\n");

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		ChangeReviewDocument document = session.Documents[0];

		Assert.HasCount(2, document.Diff.Hunks);

		foreach (DiffHunk hunk in document.Diff.Hunks)
		{
			for (int index = hunk.Original.Start; index < hunk.Original.End; index++)
				Assert.AreNotEqual("eight typed\n", document.Diff.OriginalLines[index], "A hunk never removes a line the person typed.");
		}

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.AcceptAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\neight typed\nEIGHT\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptAllAsync_AfterUndoingAnAcceptance_OffersTheHunkAgain()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		Assert.IsTrue((await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Succeeded);

		view.Type(FirstText);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.HasCount(2, session.Documents[0].Diff.Hunks, "The undone hunk is pending again.");

		Assert.IsTrue((await session.AcceptAllAsync(TestContext.CancellationToken)).Succeeded);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task RejectAllAsync_OnAnAppliedChange_AfterTypingOnALineTheChangeLeavesAlone_KeepsTheTypedLine()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		view.Type("ONE\ntwo\nthree\nfour\nMY LINE\nfive\nsix\nseven\nEIGHT\n");

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.HasCount(2, session.Documents[0].Diff.Hunks, "The typed line is no hunk of the change.");

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RejectAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one\ntwo\nthree\nfour\nMY LINE\nfive\nsix\nseven\neight\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task RejectAllAsync_OnAnAppliedChange_AfterTypingOverALineTheChangeTouched_KeepsTheTypedLineAndRestoresTheEarlierOneAfterIt()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");
		await host.ApplyAsync(host.First, FirstProposal);

		using ChangeReviewSession session = await host.StartAppliedAsync(TestContext.CancellationToken);

		view.Type("ONE\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT typed\n");

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RejectAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("one\ntwo\nthree\nfour\nfive\nsix\nseven\nEIGHT typed\neight\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public async Task AcceptAllAsync_AfterTheFirstDocumentClosed_SkipsItAndAcceptsTheSecond()
	{
		await using var host = new ReviewHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		int raised = 0;

		session.DocumentsChanged += (_, _) => raised++;

		await host.CloseAsync(host.First, first);

		ChangeReviewResult result = await session.AcceptAllAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.DocumentClosed, result.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), result.DocumentUri);
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second), "The document after the closed one took the action.");
		Assert.AreEqual(TestDocumentUris.Of(host.Second), Assert.ContainsSingle(session.Documents).DocumentUri);
		Assert.IsFalse(session.TryGetDocument(TestDocumentUris.Of(host.First), out _));
		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual(1, raised);

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptAllAsync(TestContext.CancellationToken)).Outcome,
			"The closed document is reported once."
		);
	}

	[TestMethod]
	public async Task RefreshAsync_AfterTheSecondDocumentClosed_ReportsItOnceAndKeepsTheFirst()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		await host.CloseAsync(host.Second, second);

		ChangeReviewResult refresh = await session.RefreshAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.DocumentClosed, refresh.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.Second), refresh.DocumentUri);
		Assert.AreEqual(TestDocumentUris.Of(host.First), Assert.ContainsSingle(session.Documents).DocumentUri);
		Assert.IsFalse(session.IsResolved);

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RejectAllAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RestoreAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task HunkActions_OnADocumentThatClosed_ReportDocumentClosed()
	{
		await using var host = new ReviewHost();
		TextView first = await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		DiffHunk hunk = session.Documents[0].Diff.Hunks[0];
		DocumentUri uri = TestDocumentUris.Of(host.First);

		await host.CloseAsync(host.First, first);

		Assert.AreEqual(ChangeReviewOutcome.DocumentClosed, (await session.AcceptHunkAsync(uri, hunk, TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(ChangeReviewOutcome.DocumentClosed, (await session.RejectHunkAsync(uri, hunk, TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task Actions_AfterTheDocumentWasRenamed_FollowItToItsNewUri()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		string renamedPath = await host.RenameAsync(host.First, "renamed.txt");
		DocumentUri renamed = TestDocumentUris.Of(renamedPath);

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsTrue(
			host.Store.Options.IdentityPolicy.Comparer.Equals(renamed, session.Documents[0].DocumentUri),
			"The review names the document by its new URI."
		);

		Assert.IsTrue(session.TryGetDocument(renamed, out _));
		Assert.IsFalse(session.TryGetDocument(TestDocumentUris.Of(host.First), out _));

		Assert.AreEqual(
			ChangeReviewOutcome.Completed,
			(await session.AcceptHunkAsync(renamed, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken)).Outcome
		);

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.AcceptAllAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreEqual(FirstProposal, host.ContentOf(renamedPath));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
		Assert.IsTrue(session.IsResolved);
	}

	[TestMethod]
	public async Task RefreshAsync_AfterARenameAndAnOpenOfAnotherDocumentAtTheOldUri_StaysOnTheRenamedDocument()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);
		DocumentKey reviewed = session.Documents[0].DocumentKey;

		string renamedPath = await host.RenameAsync(host.First, "renamed.txt");

		// A new file at the old path is another document, which the review never addressed.
		File.WriteAllText(host.First, "another document at the old path\n");
		await host.AttachAsync(host.First, "newcomer");

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreEqual(reviewed, session.Documents[0].DocumentKey);
		Assert.IsTrue(host.Store.Options.IdentityPolicy.Comparer.Equals(TestDocumentUris.Of(renamedPath), session.Documents[0].DocumentUri));
		Assert.AreEqual(FirstText, session.Documents[0].InitialText);
	}

	[TestMethod]
	public async Task Documents_AfterARename_KeepTheKeyOfTheDocumentUnderItsNewUri()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DocumentKey key = session.Documents[0].DocumentKey;
		DocumentUri before = session.Documents[0].DocumentUri;

		string renamedPath = await host.RenameAsync(host.First, "renamed.txt");

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(key, session.Documents[0].DocumentKey);
		Assert.AreNotEqual(before, session.Documents[0].DocumentUri);
		Assert.IsTrue(host.Store.Options.IdentityPolicy.Comparer.Equals(TestDocumentUris.Of(renamedPath), session.Documents[0].DocumentUri));
	}

	[TestMethod]
	public async Task TryGetCurrent_FindsADocumentFromAnEarlierStateOfIt_AfterARename_AndNotAfterItClosed()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		ChangeReviewDocument earlierFirst = session.Documents[0];
		ChangeReviewDocument earlierSecond = session.Documents[1];

		string renamedPath = await host.RenameAsync(host.First, "renamed.txt");

		await host.CloseAsync(host.Second, second);

		Assert.AreEqual(ChangeReviewOutcome.DocumentClosed, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsTrue(session.TryGetCurrent(earlierFirst, out ChangeReviewDocument? current));
		Assert.IsTrue(host.Store.Options.IdentityPolicy.Comparer.Equals(TestDocumentUris.Of(renamedPath), current.DocumentUri));
		Assert.IsFalse(session.TryGetCurrent(earlierSecond, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => session.TryGetCurrent(null!, out _));
	}

	[TestMethod]
	public async Task AcceptAllAsync_RightAfterARename_FollowsTheDocumentAndAcceptsEveryDocument()
	{
		await using var host = new ReviewHost();

		await host.AttachAsync(host.First, "first");
		await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		string renamedPath = await host.RenameAsync(host.First, "renamed.txt");

		ChangeReviewResult result = await session.AcceptAllAsync(TestContext.CancellationToken);

		Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
		Assert.AreEqual(FirstProposal, host.ContentOf(renamedPath));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
	}

	[TestMethod]
	public async Task ReviewedDocumentChanged_IsRaisedForARenameAndForAClose()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");
		TextView second = await host.AttachAsync(host.Second, "second");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken);

		var raised = new List<DocumentUri>();

		session.ReviewedDocumentChanged += (_, e) => raised.Add(e.DocumentUri);

		await host.RenameAsync(host.First, "renamed.txt");

		Assert.AreEqual(TestDocumentUris.Of(host.First), Assert.ContainsSingle(raised));

		raised.Clear();

		await host.CloseAsync(host.Second, second);

		Assert.AreEqual(TestDocumentUris.Of(host.Second), Assert.ContainsSingle(raised));
	}

	[TestMethod]
	public async Task Dispose_WhileAnActionWaitsForTheGate_FailsTheWaiterAndLetsTheRunningActionComplete()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		var blocker = new GatedView("blocker");
		await host.Coordinator.AttachViewAsync(TestDocumentUris.Of(host.First), blocker);

		Task<ChangeReviewResult> running = session.RefreshAsync(TestContext.CancellationToken);
		Task<ChangeReviewResult> waiting = session.RefreshAsync(TestContext.CancellationToken);

		Assert.IsFalse(running.IsCompleted, "The first action holds the gate while the view publishes.");

		session.Dispose();
		blocker.Release.SetResult();

		Assert.AreEqual(ChangeReviewOutcome.Completed, (await running.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken)).Outcome);
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task Dispose_CalledTwice_Completes()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		session.Dispose();
		session.Dispose();
	}

	[TestMethod]
	public async Task StartAsync_ACanceledToken_ReportsCanceledAndStartsNoReview()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		ChangeReviewStartResult proposed = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			cancellation.Token
		);

		ChangeReviewStartResult applied = await ChangeReviewSession.StartAppliedAsync(
			host.Coordinator,
			[new AppliedChange(TestDocumentUris.Of(host.First), FirstText)],
			cancellation.Token
		);

		Assert.AreEqual(ChangeReviewStartOutcome.Canceled, proposed.Outcome);
		Assert.AreEqual(ChangeReviewStartOutcome.Canceled, applied.Outcome);
		Assert.IsNull(proposed.Session);
		Assert.IsNull(applied.Session);
	}

	[TestMethod]
	public async Task StartAsync_ATokenCanceledWhileTheViewsPublish_ReportsCanceled()
	{
		await using var host = new ReviewHost();
		using var cancellation = new CancellationTokenSource();

		var held = new FakePublishingView("held");

		await host.Coordinator.OpenWithViewAsync(host.First, held, s_openOptions);

		held.Type("typed");
		held.OnPublish = cancellation.Cancel;

		ChangeReviewStartResult result = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			cancellation.Token
		);

		Assert.AreEqual(ChangeReviewStartOutcome.Canceled, result.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), result.DocumentUri);
	}

	[TestMethod]
	public async Task StartAsync_ADocumentThatClosesWhileTheViewsPublish_ReportsDocumentNotTrackedAndNotBlocked()
	{
		await using var host = new ReviewHost();

		var held = new FakePublishingView("held");

		DocumentSnapshot opened = (await host.Coordinator.OpenWithViewAsync(host.First, held, s_openOptions)).Snapshot!;

		held.OnPublish = () => host.Store.Close(new DocumentCloseRequest(opened.Identity));

		ChangeReviewStartResult result = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewStartOutcome.DocumentNotTracked, result.Outcome);
	}

	[TestMethod]
	public async Task StartAsync_ADocumentThatNoViewShows_ReportsNoView()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "first");

		host.Coordinator.DetachView(view);

		Assert.IsTrue(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _), "The store still tracks the document.");

		ChangeReviewStartResult proposed = await ChangeReviewSession.StartAsync(
			host.Coordinator,
			[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal)],
			TestContext.CancellationToken
		);

		ChangeReviewStartResult applied = await ChangeReviewSession.StartAppliedAsync(
			host.Coordinator,
			[new AppliedChange(TestDocumentUris.Of(host.First), FirstText)],
			TestContext.CancellationToken
		);

		Assert.AreEqual(ChangeReviewStartOutcome.NoView, proposed.Outcome);
		Assert.AreEqual(ChangeReviewStartOutcome.NoView, applied.Outcome);
		Assert.AreEqual(TestDocumentUris.Of(host.First), proposed.DocumentUri);
	}

	[TestMethod]
	public async Task AcceptedHunkCount_AfterUndoingAnAcceptance_CountsOnlyTheHunksThatAreInForce()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken);
		Assert.AreEqual(1, session.Documents[0].AcceptedHunkCount);

		view.Type(FirstText);

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(0, session.Documents[0].AcceptedHunkCount, "The undone acceptance is pending again, so it counts no more.");

		await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken);
		await session.AcceptHunkAsync(uri, session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken);

		Assert.IsTrue(session.IsResolved);
		Assert.AreEqual(2, session.Documents[0].AcceptedHunkCount);
	}

	[TestMethod]
	public async Task AcceptedHunkCount_AfterTypingOnAnUnrelatedLine_KeepsTheAcceptance()
	{
		await using var host = new ReviewHost();
		TextView view = await host.AttachAsync(host.First, "view");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		await session.AcceptHunkAsync(TestDocumentUris.Of(host.First), session.Documents[0].Diff.Hunks[0], TestContext.CancellationToken);

		view.Type("ONE\ntwo\nthree\nfour\nMY LINE\nfive\nsix\nseven\neight\n");

		Assert.AreEqual(ChangeReviewOutcome.Rebased, (await session.RefreshAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(1, session.Documents[0].AcceptedHunkCount, "The typed line settles no hunk and brings none back.");
	}

	[TestMethod]
	public async Task TryGetDocument_FindsADocumentOfTheReview_AndNothingElse()
	{
		await using var host = new ReviewHost();
		await host.AttachAsync(host.First, "first");

		using ChangeReviewSession session = await host.StartAsync(TestContext.CancellationToken, first: true, second: false);

		Assert.IsTrue(session.TryGetDocument(TestDocumentUris.Of(host.First), out ChangeReviewDocument? found));
		Assert.AreEqual(FirstText, found.BeforeText);
		Assert.IsFalse(session.TryGetDocument(TestDocumentUris.Of(host.Second), out _));
	}

	// Two files and a coordinator whose dispatcher runs each action inline on the calling thread.
	private sealed class ReviewHost : IAsyncDisposable
	{
		private readonly TemporaryFolder _directory = new();

		internal ReviewHost()
		{
			First = _directory.GetFilePath("first.txt");
			Second = _directory.GetFilePath("second.txt");

			File.WriteAllText(First, FirstText);
			File.WriteAllText(Second, SecondText);

			Store = new DocumentStore(new LocalDocumentFileSystem());
			Coordinator = new DocumentViewCoordinator(Store, Dispatcher);
		}

		internal static ScriptedUiDispatcher Dispatcher { get; } =
			new(action =>
			{
				action();
				return Task.CompletedTask;
			});

		internal string First { get; }

		internal string Second { get; }

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal async Task<TextView> AttachAsync(string path, string viewId, TimeSpan? publishDebounceDelay = null)
		{
			var view = new TextView(viewId, publishDebounceDelay);
			DocumentViewCoordinatorOpenResult opened = await Coordinator.OpenWithViewAsync(path, view, s_openOptions);

			Assert.AreEqual(DocumentViewCoordinatorOpenOutcome.Opened, opened.Outcome);

			// The open shows the text once, which is no undo step of the review.
			view.ReplaceCount = 0;
			return view;
		}

		internal async Task<ChangeReviewSession> StartAsync(CancellationToken cancellationToken, bool first = true, bool second = true)
		{
			List<ChangeProposal> proposals = [];

			if (first)
				proposals.Add(new ChangeProposal(TestDocumentUris.Of(First), FirstProposal));

			if (second)
				proposals.Add(new ChangeProposal(TestDocumentUris.Of(Second), SecondProposal));

			ChangeReviewStartResult result = await ChangeReviewSession.StartAsync(Coordinator, proposals, cancellationToken);

			return result.Session ?? throw new AssertFailedException($"The review did not start: {result.Outcome}.");
		}

		// Changes the text of an open document through the coordinator, so its views follow, as a reload of an outside write does.
		internal async Task ApplyAsync(string path, string text)
		{
			Assert.IsTrue(Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot));

			DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await Coordinator.ReplaceAsync(
				new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)
			);

			Assert.AreEqual(DocumentMutationOutcome.Changed, replaced.StoreResult?.Outcome);
		}

		// Closes a document as a host does: the last view detaches, and the store stops tracking the document.
		internal async Task CloseAsync(string path, IDocumentView view)
		{
			Coordinator.DetachView(view);

			Assert.IsTrue(Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? closing));

			await Coordinator.CloseAsync(new DocumentCloseRequest(closing.Identity));

			Assert.IsFalse(Store.TryGetSnapshot(TestDocumentUris.Of(path), out _), "The document is closed.");
		}

		// Renames the file of a document through the coordinator, so the store gives the document its new URI.
		internal async Task<string> RenameAsync(string path, string newName)
		{
			Assert.IsTrue(Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? current));

			string newPath = Path.Combine(Path.GetDirectoryName(path)!, newName);

			DocumentViewCoordinatorUnblockedResult<DocumentRenameResult> renamed = await Coordinator.RenameAsync(
				new DocumentRenameRequest(current.Identity, current.OnDiskStamp, newPath)
			);

			Assert.AreEqual(DocumentRenameOutcome.Renamed, renamed.StoreResult.Outcome);
			return newPath;
		}

		internal async Task<ChangeReviewSession> StartAppliedAsync(CancellationToken cancellationToken)
		{
			ChangeReviewStartResult result = await ChangeReviewSession.StartAppliedAsync(
				Coordinator,
				[new AppliedChange(TestDocumentUris.Of(First), FirstText)],
				cancellationToken
			);

			return result.Session ?? throw new AssertFailedException($"The review did not start: {result.Outcome}.");
		}

		internal string ContentOf(string path)
		{
			return Store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
				? snapshot.Content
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

		public async ValueTask DisposeAsync()
		{
			await Coordinator.DisposeAsync();
			await Store.DisposeAsync();

			_directory.Dispose();
		}
	}

	// A view that holds back the publication of its edits until the test releases it, so an action stays in flight.
	private sealed class GatedView(string viewId) : FakeDocumentView(viewId), IDocumentPublishingView
	{
		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public event EventHandler? Edited
		{
			add { }
			remove { }
		}

		public async ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default) => await Release.Task;
	}

	// An editor view over a string that counts the replacements the coordinator makes, one for each undo step an editor would record.
	private sealed class TextView(string viewId, TimeSpan? publishDebounceDelay) : DocumentTextViewBase(viewId, ReviewHost.Dispatcher, publishDebounceDelay)
	{
		public string Text { get; private set; } = string.Empty;

		public int ReplaceCount { get; set; }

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
			ReplaceCount++;

			HandleTextChanged();
		}
	}
}
