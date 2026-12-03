using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the commit of a synchronization: the record it creates or updates, the leases it acquires, and the directive
/// it returns.
/// </summary>
[TestClass]
public sealed class DocumentSynchronizationCommitterTests
{
	private static readonly string s_path = TestPaths.Script("committer.test");
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(s_path);

	private sealed class TestHost
	{
		private readonly object _syncRoot = new();

		internal TestHost(LineTerminatorMode serverLineTerminators = LineTerminatorMode.Standard)
		{
			Set = new TrackedDocumentSet(_syncRoot, new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive });
			Committer = new DocumentSynchronizationCommitter(_syncRoot, Set, serverLineTerminators);
		}

		internal TrackedDocumentSet Set { get; }

		internal DocumentSynchronizationCommitter Committer { get; }

		internal DocumentSynchronizationDirective? Synchronize(
			string content,
			DocumentLeaseKinds leases = DocumentLeaseKinds.None,
			bool includeChangeRange = true,
			DocumentRequestLease? requestLease = null
		)
		{
			return Committer.Synchronize(documentUri: s_document, content, leases, includeChangeRange, requestLease).Directive;
		}

		internal DocumentSynchronizationCommitResult Commit(
			string content,
			DocumentLeaseKinds leases = DocumentLeaseKinds.None,
			DocumentRequestLease? requestLease = null
		)
		{
			return Committer.Synchronize(documentUri: s_document, content, leases, includeChangeRange: true, requestLease);
		}

		internal TrackedDocumentState? Find()
		{
			lock (_syncRoot)
				return Set.TryGet(s_document, out TrackedDocumentState? state) ? state : null;
		}

		internal long NextAccessStamp()
		{
			lock (_syncRoot)
				return Set.NextAccessStamp();
		}
	}

	[TestMethod]
	public void Synchronize_ForAnUntrackedPath_CreatesAnOpenRecordAtVersionOneWithTheRequestedLeases()
	{
		var fixture = new TestHost();

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Open, directive.Value.Kind);
		Assert.AreEqual(1, directive.Value.Document.Version);
		Assert.AreEqual("local a = 1", directive.Value.Document.Content);
		Assert.AreEqual(s_path, directive.Value.Document.DocumentUri.LocalPath);
		Assert.IsNull(directive.Value.ChangeEdit);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		Assert.IsTrue(state.IsOpen);
		Assert.AreEqual(1, state.Leases.OpenLeaseCount);
		Assert.AreEqual(0, state.Leases.RequestLeaseCount);
	}

	[TestMethod]
	[DataRow(LineTerminatorMode.Standard, 0, 12, DisplayName = "StandardMode")]
	[DataRow(LineTerminatorMode.Unicode, 1, 4, DisplayName = "UnicodeMode")]
	public void Synchronize_ForAChangeAfterANextLineCharacter_CountsTheChangeRangeInTheServersLines(LineTerminatorMode mode, int line, int character)
	{
		var fixture = new TestHost(mode);

		string before = "// note" + (char)0x85 + "int a;";
		string after = "// note" + (char)0x85 + "int b;";

		fixture.Synchronize(before, DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? directive = fixture.Synchronize(after, DocumentLeaseKinds.Open);

		Assert.IsNotNull(directive);
		Assert.AreEqual(new TextPosition(line, character), directive.Value.ChangeEdit!.Value.Range.Start);
	}

	[TestMethod]
	public void Synchronize_WithARequestLease_BindsTheLeaseToTheRecordAndCountsIt()
	{
		var fixture = new TestHost();
		var lease = new DocumentRequestLease();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Request, requestLease: lease);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		Assert.IsTrue(lease.IsAcquired);
		Assert.AreEqual(s_path, lease.CurrentDocumentUri?.LocalPath);
		Assert.AreEqual(1, state.Leases.RequestLeaseCount);
		Assert.AreEqual(0, state.Leases.OpenLeaseCount);
	}

	[TestMethod]
	public void Synchronize_ForATrackedDocumentWithUnchangedContent_ReturnsNothingButKeepsTheLeasesAndRefreshesTheStamp()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");
		long stampBefore = state.LastAccessStamp;

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		Assert.IsNull(directive);
		Assert.AreEqual(2, state.Leases.OpenLeaseCount);
		Assert.AreEqual(1, state.Version);
		Assert.IsGreaterThan(stampBefore, state.LastAccessStamp);
	}

	[TestMethod]
	public void Synchronize_WhenTheHostOpensARecordOnlyARequestHolds_NamesTheHeldDocumentAndSendsNothing()
	{
		var fixture = new TestHost();
		var requestLease = new DocumentRequestLease();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Request, requestLease: requestLease);

		DocumentSynchronizationCommitResult commit = fixture.Commit("local a = 1", DocumentLeaseKinds.Open);

		Assert.IsNull(commit.Directive);
		Assert.AreEqual("local a = 1", commit.OpenedHeldDocument?.Content);
		Assert.AreEqual(s_path, commit.OpenedHeldDocument?.DocumentUri.LocalPath);
	}

	[TestMethod]
	public void Synchronize_WhenTheHostOpensAnIdleOpenRecord_NamesTheHeldDocumentAndSendsNothing()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1");

		DocumentSynchronizationCommitResult commit = fixture.Commit("local a = 1", DocumentLeaseKinds.Open);

		Assert.IsNull(commit.Directive);
		Assert.IsNotNull(commit.OpenedHeldDocument);
	}

	[TestMethod]
	public void Synchronize_WhenTheHostHoldsTheRecordAlready_NamesNoHeldDocument()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		DocumentSynchronizationCommitResult commit = fixture.Commit("local a = 1", DocumentLeaseKinds.Open);

		Assert.IsNull(commit.Directive);
		Assert.IsNull(commit.OpenedHeldDocument);
	}

	[TestMethod]
	public void Synchronize_ForARequestOnAHeldRecord_NamesNoHeldDocument()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1");

		DocumentSynchronizationCommitResult commit = fixture.Commit("local a = 1", DocumentLeaseKinds.Request, new DocumentRequestLease());

		Assert.IsNull(commit.Directive);
		Assert.IsNull(commit.OpenedHeldDocument);
	}

	[TestMethod]
	public void Synchronize_WhenTheHostOpensARecordWithOtherText_SendsTheChangeAndNamesNoHeldDocument()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1");

		DocumentSynchronizationCommitResult commit = fixture.Commit("local a = 2", DocumentLeaseKinds.Open);

		Assert.AreEqual(DocumentSynchronizationKind.Change, commit.Directive?.Kind);
		Assert.IsNull(commit.OpenedHeldDocument);
	}

	[TestMethod]
	public void Synchronize_ForARecordThatIsNotOpenOnTheServer_ReopensItWithANewVersion()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		state.MarkDocumentClosed();

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local a = 1");

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Open, directive.Value.Kind);
		Assert.AreEqual(2, directive.Value.Document.Version);
		Assert.IsTrue(state.IsOpen);
	}

	[TestMethod]
	public void Synchronize_ForARecordWithUnknownServerContent_SendsTheWholeTextEvenWhenItEqualsTheTrackedText()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		state.MarkServerContentUnknown();

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local a = 1");

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Change, directive.Value.Kind);
		Assert.IsNull(directive.Value.ChangeEdit);
		Assert.AreEqual("local a = 1", directive.Value.Document.Content);
		Assert.AreEqual(2, directive.Value.Document.Version);
		Assert.IsFalse(state.IsServerContentUnknown);

		// The whole text restored what the server holds, so the next synchronization of that text sends nothing.
		Assert.IsNull(fixture.Synchronize("local a = 1"));
	}

	[TestMethod]
	public void Synchronize_ForARecordWithUnknownServerContentAndNewText_SendsTheWholeTextWithoutARange()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		state.MarkServerContentUnknown();

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local b = 1");

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Change, directive.Value.Kind);
		Assert.IsNull(directive.Value.ChangeEdit);
		Assert.AreEqual("local b = 1", directive.Value.Document.Content);
		Assert.IsFalse(state.IsServerContentUnknown);
	}

	[TestMethod]
	public void Synchronize_AfterMarkingAClosedRecordUnknown_OpensIt()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		state.MarkDocumentClosed();
		state.MarkServerContentUnknown();

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local a = 1");

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Open, directive.Value.Kind);
		Assert.IsFalse(state.IsServerContentUnknown);
	}

	[TestMethod]
	public void Synchronize_WithChangedContent_ReturnsTheChangeWithItsRangeAndTheCommittedVersion()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local b = 1");

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Change, directive.Value.Kind);
		Assert.AreEqual(2, directive.Value.Document.Version);
		Assert.AreEqual("local b = 1", directive.Value.Document.Content);
		Assert.IsNotNull(directive.Value.ChangeEdit);
		Assert.AreEqual("b", directive.Value.ChangeEdit.Value.Text);
		Assert.AreEqual("local b = 1", fixture.Find()?.Content);
	}

	[TestMethod]
	public void Synchronize_WithChangedContentAndNoChangeRangeRequested_ReturnsTheChangeWithoutARange()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? directive = fixture.Synchronize("local b = 1", includeChangeRange: false);

		Assert.IsNotNull(directive);
		Assert.AreEqual(DocumentSynchronizationKind.Change, directive.Value.Kind);
		Assert.IsNull(directive.Value.ChangeEdit);
		Assert.AreEqual(2, directive.Value.Document.Version);
	}

	[TestMethod]
	public void Synchronize_WithARequestLeaseButNoRequestFlag_ThrowsAndTracksNothing()
	{
		var fixture = new TestHost();

		Assert.ThrowsExactly<ArgumentException>(() =>
			fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open, requestLease: new DocumentRequestLease())
		);

		Assert.IsNull(fixture.Find());
	}

	[TestMethod]
	public void Synchronize_WithTheRequestFlagButNoLease_ThrowsAndTracksNothing()
	{
		var fixture = new TestHost();

		Assert.ThrowsExactly<ArgumentException>(() => fixture.Synchronize("local a = 1", DocumentLeaseKinds.Request));
		Assert.IsNull(fixture.Find());
	}

	[TestMethod]
	public void Synchronize_WithALeaseThatWasBoundAlready_ThrowsAndLeavesTheRecordUntouched()
	{
		var fixture = new TestHost();
		var lease = new DocumentRequestLease();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Request, requestLease: lease);

		TrackedDocumentState state = fixture.Find() ?? throw new AssertFailedException("The record should be tracked.");

		Assert.ThrowsExactly<InvalidOperationException>(() => fixture.Synchronize("local b = 1", DocumentLeaseKinds.Request, requestLease: lease));

		Assert.AreEqual(1, state.Leases.RequestLeaseCount);
		Assert.AreEqual("local a = 1", state.Content);
	}

	[TestMethod]
	public void Synchronize_TakesAFreshAccessStampForEveryCall()
	{
		var fixture = new TestHost();

		fixture.Synchronize("local a = 1", DocumentLeaseKinds.Open);

		long created = (fixture.Find() ?? throw new AssertFailedException("The record should be tracked.")).LastAccessStamp;
		long unrelated = fixture.NextAccessStamp();

		fixture.Synchronize("local a = 1");

		long refreshed = (fixture.Find() ?? throw new AssertFailedException("The record should be tracked.")).LastAccessStamp;

		Assert.IsGreaterThan(created, unrelated);
		Assert.IsGreaterThan(unrelated, refreshed);
	}
}
