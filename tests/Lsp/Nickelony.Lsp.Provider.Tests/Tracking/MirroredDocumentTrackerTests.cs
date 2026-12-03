namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed partial class MirroredDocumentTrackerTests
{
	[TestMethod]
	public void Synchronize_RepeatedOpenCallsRequireMatchingCloseCalls()
	{
		string filePath = TestPaths.Script("repeated-open.ext");

		var tracker = new MirroredDocumentTracker();

		Assert.IsNotNull(tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open));
		Assert.IsNull(tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open));

		DocumentCloseResult firstCloseResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.StillOpen, firstCloseResult.Outcome);
		Assert.IsNull(firstCloseResult.ClosingDocument);

		DocumentCloseResult finalCloseResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, finalCloseResult.Outcome);
		Assert.IsNotNull(finalCloseResult.ClosingDocument);

		DocumentCloseResult repeatedCloseResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Untracked, repeatedCloseResult.Outcome);
		Assert.IsNull(repeatedCloseResult.ClosingDocument);
	}

	[TestMethod]
	public void GetOpenDocumentSnapshot_ReturnsOnlyADocumentTheServerHoldsOpen()
	{
		string openPath = TestPaths.Script("open-snapshot.ext");
		string idlePath = TestPaths.Script("idle-snapshot.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(openPath, "return 1", leases: DocumentLeaseKinds.Open);

		// An idle record is open on the server too, because an update sends the open that creates it.
		tracker.Synchronize(idlePath, "return 2");

		Assert.AreEqual("return 1", tracker.GetOpenDocumentSnapshot(LocalPath.Normalize(openPath))?.Content);
		Assert.AreEqual("return 2", tracker.GetOpenDocumentSnapshot(LocalPath.Normalize(idlePath))?.Content);
		Assert.IsNull(tracker.GetOpenDocumentSnapshot(LocalPath.Normalize(TestPaths.Script("untracked-snapshot.ext"))));

		tracker.InvalidateServerSynchronization(openPath);

		Assert.IsNull(tracker.GetOpenDocumentSnapshot(LocalPath.Normalize(openPath)));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(openPath));
	}

	[TestMethod]
	public void HoldsContent_IsTrueOnlyWhileTheDocumentHoldsExactlyTheContent()
	{
		string filePath = TestPaths.Script("holds-content.ext");

		var tracker = new MirroredDocumentTracker();

		Assert.IsFalse(tracker.HoldsContent(filePath, "return 1"));

		tracker.Synchronize(filePath, "return 1");

		Assert.IsTrue(tracker.HoldsContent(filePath, "return 1"));
		Assert.IsFalse(tracker.HoldsContent(filePath, "return 2"));
		Assert.IsFalse(tracker.HoldsContent(filePath, "RETURN 1"));

		tracker.Synchronize(filePath, "return 2");

		Assert.IsFalse(tracker.HoldsContent(filePath, "return 1"));
		Assert.IsTrue(tracker.HoldsContent(filePath, "return 2"));
	}

	[TestMethod]
	public void Synchronize_CaseSensitivePathComparison_TracksPathsThatDifferOnlyByCaseSeparately()
	{
		var tracker = new MirroredDocumentTracker(TestOptions.CaseSensitive.IdentityPolicy);

		tracker.Synchronize(TestPaths.Script("Case.ext"), "return 1");
		tracker.Synchronize(TestPaths.Script("CASE.ext"), "return 2");

		Assert.AreEqual("return 1", tracker.GetDocumentSnapshot(TestPaths.Script("Case.ext"))?.Content);
		Assert.AreEqual("return 2", tracker.GetDocumentSnapshot(TestPaths.Script("CASE.ext"))?.Content);
	}

	[TestMethod]
	public void Synchronize_CaseInsensitivePathComparison_TreatsPathsThatDifferOnlyByCaseAsOneDocument()
	{
		var tracker = new MirroredDocumentTracker(TestOptions.CaseInsensitive.IdentityPolicy);

		tracker.Synchronize(TestPaths.Script("Case.ext"), "return 1");
		tracker.Synchronize(TestPaths.Script("CASE.ext"), "return 2");

		Assert.AreEqual("return 2", tracker.GetDocumentSnapshot(TestPaths.Script("case.ext"))?.Content);
	}

	[TestMethod]
	public void Synchronize_AnOpenSpelledInAnotherCase_KeepsTheFirstSpellingForTheServerAndTheLatestForTheHost()
	{
		var tracker = new MirroredDocumentTracker(TestOptions.CaseInsensitive.IdentityPolicy);

		var first = DocumentUri.FromLocalPath(TestPaths.Script("spelling.ext"));
		var second = DocumentUri.FromLocalPath(TestPaths.Script("SPELLING.EXT"));

		tracker.Synchronize(documentUri: first, content: "return 1", leases: DocumentLeaseKinds.Open, includeChangeRange: true, requestLease: null);
		tracker.Synchronize(documentUri: second, content: "return 1", leases: DocumentLeaseKinds.Open, includeChangeRange: true, requestLease: null);

		MirroredDocumentSnapshot snapshot = tracker.GetDocumentSnapshot(second) ?? throw new AssertFailedException("The document should be tracked.");

		Assert.AreSame(first, snapshot.DocumentUri);
		Assert.AreSame(second, snapshot.HostDocumentUri);
		Assert.AreSame(second, tracker.GetHostDocumentUri(first));
	}

	[TestMethod]
	public void Synchronize_WithoutLeasesCreatesTrackedDocument()
	{
		string filePath = TestPaths.Script("idle.ext");

		var tracker = new MirroredDocumentTracker();

		DocumentSynchronizationDirective? request = tracker.Synchronize(filePath, "return 1");

		Assert.IsNotNull(request);
		Assert.AreEqual(DocumentSynchronizationKind.Open, request.Value.Kind);
		Assert.IsNotNull(tracker.GetDocumentSnapshot(filePath));

		DocumentCloseResult closingResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closingResult.Outcome);
		Assert.IsNotNull(closingResult.ClosingDocument);
		Assert.IsNull(tracker.GetDocumentSnapshot(filePath));
	}

	[TestMethod]
	public void Synchronize_AfterCloseCreatesFreshStateWithNewContent()
	{
		string filePath = TestPaths.Script("after-close.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);

		Assert.AreEqual(DocumentCloseOutcome.Closed, tracker.Close(filePath).Outcome);

		DocumentSynchronizationDirective? reopenRequest = tracker.Synchronize(filePath, "return 2");

		Assert.IsNotNull(reopenRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Open, reopenRequest.Value.Kind);
		Assert.AreEqual("return 2", reopenRequest.Value.Document.Content);
		Assert.AreEqual(1, reopenRequest.Value.Document.Version);
	}

	[TestMethod]
	public void Synchronize_WithChangedContent_ReportsIncrementalChangeRange()
	{
		string filePath = TestPaths.Script("incremental.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? changeRequest = tracker.Synchronize(filePath, "return 2", leases: DocumentLeaseKinds.Open);

		Assert.IsNotNull(changeRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Change, changeRequest.Value.Kind);
		Assert.IsNotNull(changeRequest.Value.ChangeEdit);

		DocumentChangeEdit changeEdit = changeRequest.Value.ChangeEdit!.Value;

		Assert.AreEqual("2", changeEdit.Text);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 7), new TextPosition(0, 8)), changeEdit.Range);
		Assert.AreEqual("return 2", changeRequest.Value.Document.Content);
	}

	[TestMethod]
	[DataRow("one\r\ntwo\r\nthree", "one\r\ntwo\r\nthreeX", 2, 5, 2, 5, "X", DisplayName = "InsertionOnALaterLine")]
	[DataRow("a\r\nb", "ab", 0, 1, 1, 0, "", DisplayName = "DeletionOfACrLfTerminator")]
	[DataRow("a\rb\nc", "a\rX\nc", 1, 0, 1, 1, "X", DisplayName = "ReplacementAfterALoneCr")]
	public void Synchronize_WithChangedContent_ReportsTheChangeRangeAsLineAndCharacterPositions(
		string previousContent,
		string content,
		int startLine,
		int startCharacter,
		int endLine,
		int endCharacter,
		string expectedText
	)
	{
		string filePath = TestPaths.Script("incremental-positions.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, previousContent, leases: DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? changeRequest = tracker.Synchronize(filePath, content, leases: DocumentLeaseKinds.Open);

		Assert.IsNotNull(changeRequest);
		Assert.IsNotNull(changeRequest.Value.ChangeEdit);

		DocumentChangeEdit changeEdit = changeRequest.Value.ChangeEdit!.Value;

		Assert.AreEqual(expectedText, changeEdit.Text);

		Assert.AreEqual(
			new TextPositionRange(new TextPosition(startLine, startCharacter), new TextPosition(endLine, endCharacter)),
			changeEdit.Range
		);
	}

	[TestMethod]
	public void Synchronize_WithoutChangeRange_ReportsChangeWithoutRange()
	{
		string filePath = TestPaths.Script("no-range.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);

		DocumentSynchronizationDirective? changeRequest = tracker.Synchronize(filePath, "return 2", includeChangeRange: false);

		Assert.IsNotNull(changeRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Change, changeRequest.Value.Kind);
		Assert.IsNull(changeRequest.Value.ChangeEdit);
		Assert.AreEqual("return 2", changeRequest.Value.Document.Content);
	}

	[TestMethod]
	public void Rename_UnknownSourceDoesNotCreateDestinationState()
	{
		string oldFilePath = TestPaths.Script("missing.ext");
		string newFilePath = TestPaths.Script("created.ext");

		var tracker = new MirroredDocumentTracker();

		Assert.AreEqual(MirroredDocumentRenameOutcome.SourceUntracked, tracker.Rename(oldFilePath, newFilePath, "return 1").Outcome);
		Assert.IsNull(tracker.GetDocumentSnapshot(oldFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(newFilePath));
	}

	[TestMethod]
	public void Rename_PreservesTrackedContentAndLeases()
	{
		string oldFilePath = TestPaths.Script("before.ext");
		string newFilePath = TestPaths.Script("after.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(oldFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		tracker.Synchronize(
			filePath: oldFilePath,
			content: "return 1",
			leases: DocumentLeaseKinds.Open | DocumentLeaseKinds.Request,
			requestLease: requestLease
		);

		MirroredDocumentRenameResult result = tracker.Rename(oldFilePath, newFilePath, "return 1");

		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, result.Outcome);
		Assert.IsNotNull(result.Directive);

		DocumentRenameDirective renameRequest = result.Directive!.Value;

		Assert.IsTrue(renameRequest.ReopenServerDocument);
		Assert.AreEqual("return 1", renameRequest.RenamedDocument.Content);
		Assert.AreEqual(1, renameRequest.RenamedDocument.Version);
		Assert.IsNull(tracker.GetDocumentSnapshot(oldFilePath));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(newFilePath));

		Assert.AreEqual(DocumentCloseOutcome.StillOpen, tracker.Close(newFilePath).Outcome);
		Assert.AreEqual(DocumentCloseOutcome.BusyWithRequests, tracker.Close(newFilePath).Outcome);

		// The identity-bound release drains the request lease on the renamed record; the idle record is then
		// removed by the explicit close.
		tracker.ReleaseRequestByLease(requestLease);

		DocumentCloseResult finalResult = tracker.Close(newFilePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, finalResult.Outcome);
		Assert.IsNotNull(finalResult.ClosingDocument);
		Assert.IsNull(tracker.GetDocumentSnapshot(newFilePath));
	}

	[TestMethod]
	public void ReleaseRequestByLease_FindsTheRecordAfterAMove()
	{
		string oldFilePath = TestPaths.Script("before-release.ext");
		string newFilePath = TestPaths.Script("after-release.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(
			filePath: oldFilePath,
			content: "return 1",
			leases: DocumentLeaseKinds.Open | DocumentLeaseKinds.Request,
			requestLease: requestLease
		);

		Assert.IsTrue(requestLease.IsAcquired);
		Assert.AreEqual(LocalPath.Normalize(oldFilePath), requestLease.CurrentDocumentUri?.LocalPath);

		MirroredDocumentRenameResult result = tracker.Rename(oldFilePath, newFilePath, "return 1");

		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, result.Outcome);
		Assert.IsNotNull(result.Directive);
		Assert.AreEqual(LocalPath.Normalize(newFilePath), requestLease.CurrentDocumentUri?.LocalPath);

		// The identity-bound release drains the lease on the renamed record, so the record becomes closable.
		tracker.ReleaseRequestByLease(requestLease);

		DocumentCloseResult closingResult = tracker.Close(newFilePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closingResult.Outcome);
		Assert.IsNotNull(closingResult.ClosingDocument);

		// Releasing the same lease again is a no-op rather than consuming another lease.
		tracker.ReleaseRequestByLease(requestLease);
		Assert.AreEqual(DocumentCloseOutcome.Untracked, tracker.Close(newFilePath).Outcome);
	}

	[TestMethod]
	public void Synchronize_WithAReusedRequestLease_ThrowsInsteadOfLosingTheReleaseHandle()
	{
		string filePath = TestPaths.Script("reused-lease.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: requestLease);
		tracker.ReleaseRequestByLease(requestLease);

		// The single-use lease cannot acquire a second lease; the failed call must not leak the
		// first acquisition.
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			tracker.Synchronize(filePath, content: "return 2", leases: DocumentLeaseKinds.Request, requestLease: requestLease)
		);

		Assert.AreEqual(DocumentCloseOutcome.Closed, tracker.Close(filePath).Outcome);
	}

	[TestMethod]
	public void Synchronize_WithALeaseButNoAcquisition_Throws()
	{
		string filePath = TestPaths.Script("lease-without-acquisition.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		Assert.ThrowsExactly<ArgumentException>(() => tracker.Synchronize(filePath, "return 1", requestLease: requestLease));
		Assert.IsFalse(requestLease.IsAcquired);
	}

	[TestMethod]
	public void Synchronize_WithRequestLeasePolicyButNoLeaseObject_Throws()
	{
		string filePath = TestPaths.Script("request-lease-without-object.ext");

		var tracker = new MirroredDocumentTracker();

		// A request lease acquired without a lease object could never be released, so the tracker rejects it instead
		// of leaving the record permanently request-busy.
		Assert.ThrowsExactly<ArgumentException>(() => tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Request));
	}

	[TestMethod]
	public void Rename_WhenAHostHoldsTheDestinationOpen_MergesTheSourceIntoItAndMovesTheLeases()
	{
		string oldFilePath = TestPaths.Script("source.ext");
		string newFilePath = TestPaths.Script("target.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(oldFilePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(newFilePath, "return 2", leases: DocumentLeaseKinds.Open);

		MirroredDocumentRenameResult result = tracker.Rename(oldFilePath, newFilePath, content: "return 1", hostVersion: 7);

		Assert.AreEqual(MirroredDocumentRenameOutcome.DestinationMerged, result.Outcome);
		Assert.IsNotNull(result.Directive);

		DocumentRenameDirective directive = result.Directive.Value;

		Assert.IsTrue(directive.MergedIntoDestination);
		Assert.IsTrue(directive.ReopenServerDocument);
		Assert.AreEqual("return 1", directive.PreviousDocument?.Content);
		Assert.AreEqual("return 2", directive.ReplacedDocument?.Content);
		Assert.AreEqual("return 1", directive.RenamedDocument.Content);
		Assert.IsNull(tracker.GetDocumentSnapshot(oldFilePath));

		MirroredDocumentSnapshot? destinationDocument = tracker.GetDocumentSnapshot(newFilePath);

		Assert.IsNotNull(destinationDocument);
		Assert.AreEqual("return 1", destinationDocument.Content);
		Assert.AreEqual(2, destinationDocument.Version);
		Assert.AreEqual(7, tracker.GetHostVersion(newFilePath, destinationDocument.Version));

		// The destination holds its own open lease and the one of the source, so the first close leaves it open.
		Assert.AreEqual(DocumentCloseOutcome.StillOpen, tracker.Close(newFilePath).Outcome);

		DocumentCloseResult closedDestinationResult = tracker.Close(newFilePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closedDestinationResult.Outcome);
		Assert.AreEqual("return 1", closedDestinationResult.ClosingDocument?.Content);
	}

	[TestMethod]
	public void Rename_WhenAHostHoldsTheDestinationOpenWithTheSameContent_DoesNotReopenIt()
	{
		string oldFilePath = TestPaths.Script("source.ext");
		string newFilePath = TestPaths.Script("target.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(oldFilePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(newFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		DocumentRenameDirective directive = tracker.Rename(oldFilePath, newFilePath, "return 1").Directive!.Value;

		Assert.IsFalse(directive.ReopenServerDocument);
		Assert.IsNull(directive.ReplacedDocument);
		Assert.IsNotNull(directive.PreviousDocument);
		Assert.AreEqual(1, tracker.GetDocumentSnapshot(newFilePath)?.Version);
	}

	[TestMethod]
	public void Rename_WhenNoHostHoldsTheDestinationOpen_ReplacesItsRecord()
	{
		string oldFilePath = TestPaths.Script("source.ext");
		string newFilePath = TestPaths.Script("target.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(oldFilePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(filePath: newFilePath, content: "return 2", leases: DocumentLeaseKinds.Request, requestLease: requestLease);

		tracker.ReleaseRequestByLease(requestLease);

		MirroredDocumentRenameResult result = tracker.Rename(oldFilePath, newFilePath, "return 1");

		Assert.AreEqual(MirroredDocumentRenameOutcome.DestinationReplaced, result.Outcome);
		Assert.IsNotNull(result.Directive);

		DocumentRenameDirective directive = result.Directive.Value;

		Assert.IsFalse(directive.MergedIntoDestination);
		Assert.IsTrue(directive.ReopenServerDocument);
		Assert.AreEqual("return 2", directive.ReplacedDocument?.Content);
		Assert.IsNull(tracker.GetDocumentSnapshot(oldFilePath));
		Assert.AreEqual("return 1", tracker.GetDocumentSnapshot(newFilePath)?.Content);
		Assert.AreEqual(DocumentCloseOutcome.Closed, tracker.Close(newFilePath).Outcome);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Rename_WhenTheDestinationCannotBecomeAFileUri_ThrowsAndKeepsTheRecordUnderItsOldPath()
	{
		string oldFilePath = TestPaths.Script("uri-before.ext");

		// A UNC host with a space is a valid local path that has no file URI.
		const string newFilePath = @"\\bad host\share\uri-after.ext";

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(
			filePath: oldFilePath,
			content: "return 1",
			leases: DocumentLeaseKinds.Open | DocumentLeaseKinds.Request,
			requestLease: requestLease
		);

		Assert.ThrowsExactly<UriFormatException>(() => tracker.Rename(oldFilePath, newFilePath, "return 1"));

		// The failed rename left the record reachable under its old path, so its lease still releases and its document still closes.
		Assert.IsNotNull(tracker.GetDocumentSnapshot(oldFilePath));
		Assert.AreEqual(LocalPath.Normalize(oldFilePath), requestLease.CurrentDocumentUri?.LocalPath);

		tracker.ReleaseRequestByLease(requestLease);

		Assert.AreEqual(DocumentCloseOutcome.Closed, tracker.Close(oldFilePath).Outcome);
		Assert.IsNull(tracker.GetDocumentSnapshot(oldFilePath));
	}

	[TestMethod]
	public void Rename_CaseOnlyDifferenceUnderACaseSensitiveComparison_RenamesTheDocument()
	{
		string directoryPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MirroredDocumentTrackerTests"));
		string originalFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "test.ext"));
		string renamedFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "TEST.ext"));

		var tracker = new MirroredDocumentTracker(TestOptions.CaseSensitive.IdentityPolicy);
		tracker.Synchronize(originalFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		MirroredDocumentRenameResult result = tracker.Rename(originalFilePath, renamedFilePath, "return 2");

		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, result.Outcome);
		Assert.AreEqual("return 2", result.Directive?.RenamedDocument.Content);
		Assert.IsNull(tracker.GetDocumentSnapshot(originalFilePath));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(renamedFilePath));
	}

	[TestMethod]
	public void Rename_CaseOnlyDifferenceUnderACaseInsensitiveComparison_LeavesTheSameDocumentInPlace()
	{
		string directoryPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MirroredDocumentTrackerTests"));
		string originalFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "test.ext"));
		string renamedFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "TEST.ext"));

		var tracker = new MirroredDocumentTracker(TestOptions.CaseInsensitive.IdentityPolicy);
		tracker.Synchronize(originalFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		MirroredDocumentRenameResult result = tracker.Rename(originalFilePath, renamedFilePath, "return 1");

		Assert.AreEqual(MirroredDocumentRenameOutcome.DocumentsEquivalent, result.Outcome);
		Assert.IsNull(result.Directive);
		Assert.IsNotNull(tracker.GetDocumentSnapshot(originalFilePath));

		MirroredDocumentSnapshot? aliasedDocument = tracker.GetDocumentSnapshot(renamedFilePath);

		Assert.IsNotNull(aliasedDocument);
		Assert.AreEqual(originalFilePath, aliasedDocument.DocumentUri.LocalPath);

		// The server keeps its spelling, and the events of the host take the new one.
		Assert.AreEqual(renamedFilePath, aliasedDocument.HostDocumentUri.LocalPath);
	}

	[TestMethod]
	public void Rename_CaseOnlyDifferenceInATrackerWithBothKindsOfVolume_FollowsTheVolumeOfEachFile()
	{
		string sensitiveVolume = TestPaths.Script("cs");

		var identityPolicy = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [sensitiveVolume] = LocalPathComparisonPolicy.CaseSensitive },
		};

		var tracker = new MirroredDocumentTracker(identityPolicy);

		string insensitiveOld = LocalPath.Normalize(TestPaths.Script("Case.ext"));
		string insensitiveNew = LocalPath.Normalize(TestPaths.Script("CASE.ext"));
		string sensitiveOld = LocalPath.Normalize(Path.Combine(sensitiveVolume, "Case.ext"));
		string sensitiveNew = LocalPath.Normalize(Path.Combine(sensitiveVolume, "CASE.ext"));

		tracker.Synchronize(insensitiveOld, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(sensitiveOld, "return 1", leases: DocumentLeaseKinds.Open);

		MirroredDocumentRenameResult insensitive = tracker.Rename(insensitiveOld, insensitiveNew, "return 1");
		MirroredDocumentRenameResult sensitive = tracker.Rename(sensitiveOld, sensitiveNew, "return 1");

		Assert.AreEqual(MirroredDocumentRenameOutcome.DocumentsEquivalent, insensitive.Outcome);
		Assert.IsNull(insensitive.Directive);
		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, sensitive.Outcome);
		Assert.IsNotNull(sensitive.Directive);

		Assert.IsNull(tracker.GetDocumentSnapshot(sensitiveOld));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(sensitiveNew));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(insensitiveOld));
	}

	[TestMethod]
	public void Rename_OntoTheCaseVariantOfAnotherTrackedDocument_MergesOnlyWhereTheVolumeCallsThemOne()
	{
		string volume = TestPaths.Script("ci");

		var identityPolicy = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseInsensitive },
		};

		var tracker = new MirroredDocumentTracker(identityPolicy);

		string insideSource = LocalPath.Normalize(Path.Combine(volume, "source.ext"));
		string insideOccupant = LocalPath.Normalize(Path.Combine(volume, "Target.ext"));
		string insideTarget = LocalPath.Normalize(Path.Combine(volume, "TARGET.ext"));
		string outsideSource = LocalPath.Normalize(TestPaths.Script("source.ext"));
		string outsideOccupant = LocalPath.Normalize(TestPaths.Script("Target.ext"));
		string outsideTarget = LocalPath.Normalize(TestPaths.Script("TARGET.ext"));

		foreach (string path in new[] { insideSource, insideOccupant, outsideSource, outsideOccupant })
			tracker.Synchronize(path, "return 1", leases: DocumentLeaseKinds.Open);

		Assert.AreEqual(MirroredDocumentRenameOutcome.DestinationMerged, tracker.Rename(insideSource, insideTarget, "return 1").Outcome);
		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, tracker.Rename(outsideSource, outsideTarget, "return 1").Outcome);
	}

	[TestMethod]
	public void Synchronize_AndLookup_NormalizeEquivalentPaths()
	{
		string canonicalFilePath = Path.Combine(
			path1: Path.GetTempPath(),
			path2: "MirroredDocumentTrackerTests",
			path3: "scripts",
			path4: "test.ext"
		);

		string directoryPath =
			Path.GetDirectoryName(canonicalFilePath) ?? throw new InvalidOperationException("The canonical test file path did not have a directory.");

		string aliasedFilePath = Path.Combine(directoryPath, ".", Path.GetFileName(canonicalFilePath));

		var tracker = new MirroredDocumentTracker();

		DocumentSynchronizationDirective? synchronizationRequest = tracker.Synchronize(
			canonicalFilePath,
			"return 1",
			leases: DocumentLeaseKinds.Open
		);

		Assert.IsNotNull(synchronizationRequest);
		Assert.AreEqual(LocalPath.Normalize(canonicalFilePath), synchronizationRequest.Value.Document.DocumentUri.LocalPath);

		MirroredDocumentSnapshot? snapshot = tracker.GetDocumentSnapshot(aliasedFilePath);

		Assert.IsNotNull(snapshot);
		Assert.AreEqual(LocalPath.Normalize(canonicalFilePath), snapshot.DocumentUri.LocalPath);

		DocumentCloseResult closedResult = tracker.Close(aliasedFilePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closedResult.Outcome);
		Assert.IsNotNull(closedResult.ClosingDocument);
		Assert.IsNull(tracker.GetDocumentSnapshot(canonicalFilePath));
	}

	[TestMethod]
	public void Close_RemovesTrackedDocumentWhileRestartReplayIsPending()
	{
		string filePath = TestPaths.Script("pending.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);

		IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen = tracker.PrepareForRestart();

		Assert.HasCount(1, documentsToReopen);

		DocumentCloseResult closingResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closingResult.Outcome);
		Assert.IsNull(closingResult.ClosingDocument);
		Assert.IsNull(tracker.GetDocumentSnapshot(filePath));
	}

	[TestMethod]
	public void Close_PreservesRequestOwnedTrackedDocumentUntilRequestRelease()
	{
		string filePath = TestPaths.Script("request-owned.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: requestLease);

		DocumentCloseResult closingResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.BusyWithRequests, closingResult.Outcome);
		Assert.IsNull(closingResult.ClosingDocument);
		Assert.IsNotNull(tracker.GetDocumentSnapshot(filePath));

		tracker.ReleaseRequestByLease(requestLease);

		DocumentCloseResult closedResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, closedResult.Outcome);
		Assert.IsNotNull(closedResult.ClosingDocument);
		Assert.IsNull(tracker.GetDocumentSnapshot(filePath));
	}

	[TestMethod]
	public void Synchronize_ReopensTrackedDocumentAfterRestartPreparation()
	{
		string filePath = TestPaths.Script("reopen.ext");

		var tracker = new MirroredDocumentTracker();

		DocumentSynchronizationDirective? initialRequest = tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);

		Assert.IsNotNull(initialRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Open, initialRequest.Value.Kind);

		IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen = tracker.PrepareForRestart();
		DocumentSynchronizationDirective? reopenRequest = tracker.Synchronize(filePath, "return 2", leases: DocumentLeaseKinds.Open);

		Assert.HasCount(1, documentsToReopen);
		Assert.AreEqual(filePath, documentsToReopen[0].DocumentUri.LocalPath);
		Assert.IsNotNull(reopenRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Open, reopenRequest.Value.Kind);
		Assert.AreEqual(filePath, reopenRequest.Value.Document.DocumentUri.LocalPath);
		Assert.AreEqual("return 2", reopenRequest.Value.Document.Content);
		Assert.AreEqual(2, reopenRequest.Value.Document.Version);

		MirroredDocumentSnapshot? reopenedDocument = tracker.GetDocumentSnapshot(filePath);

		Assert.IsNotNull(reopenedDocument);
		Assert.AreEqual("return 2", reopenedDocument.Content);
		Assert.AreEqual(2, reopenedDocument.Version);
		Assert.AreEqual(DocumentCloseOutcome.StillOpen, tracker.Close(filePath).Outcome);

		DocumentCloseResult finalClosedResult = tracker.Close(filePath);

		Assert.AreEqual(DocumentCloseOutcome.Closed, finalClosedResult.Outcome);
		Assert.IsNotNull(finalClosedResult.ClosingDocument);
	}

	[TestMethod]
	public void TrimIdleDocuments_RemovesOldestIdleDocuments()
	{
		string firstFilePath = TestPaths.Script("first.ext");
		string secondFilePath = TestPaths.Script("second.ext");
		string thirdFilePath = TestPaths.Script("third.ext");

		var tracker = new MirroredDocumentTracker();

		// A synchronization without leases leaves an idle server-open record behind, which is exactly the state
		// the trim evicts once a newer document pushes it out.
		tracker.Synchronize(firstFilePath, "return 1");
		tracker.Synchronize(secondFilePath, "return 2");
		tracker.Synchronize(thirdFilePath, "return 3");

		IReadOnlyList<MirroredDocumentSnapshot> trimmedDocuments = tracker.TrimIdleDocuments(1);

		Assert.HasCount(2, trimmedDocuments);

		Assert.AreSequenceEqual(
			[firstFilePath, secondFilePath],
			[trimmedDocuments[0].DocumentUri.LocalPath, trimmedDocuments[1].DocumentUri.LocalPath],
			SequenceOrder.InAnyOrder
		);

		Assert.IsNull(tracker.GetDocumentSnapshot(firstFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(secondFilePath));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(thirdFilePath));
		Assert.IsEmpty(tracker.TrimIdleDocuments(1));
	}

	[TestMethod]
	public void TrimIdleDocuments_KeepsTheDocumentThatWasSynchronizedMostRecently()
	{
		string firstFilePath = TestPaths.Script("first-recent.ext");
		string secondFilePath = TestPaths.Script("second-recent.ext");
		string thirdFilePath = TestPaths.Script("third-recent.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(firstFilePath, "return 1");
		tracker.Synchronize(secondFilePath, "return 2");
		tracker.Synchronize(thirdFilePath, "return 3");

		// A synchronization that changes nothing still counts as use, so the oldest record becomes the newest.
		Assert.IsNull(tracker.Synchronize(firstFilePath, "return 1"));

		Assert.HasCount(2, tracker.TrimIdleDocuments(1));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(firstFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(secondFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(thirdFilePath));
	}

	[TestMethod]
	public void TrimIdleDocuments_TreatsAReleasedRequestLeaseAsRecentUse()
	{
		string firstFilePath = TestPaths.Script("first-released.ext");
		string secondFilePath = TestPaths.Script("second-released.ext");
		string thirdFilePath = TestPaths.Script("third-released.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(filePath: firstFilePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: requestLease);
		tracker.Synchronize(secondFilePath, "return 2");
		tracker.Synchronize(thirdFilePath, "return 3");

		tracker.ReleaseRequestByLease(requestLease);

		Assert.HasCount(2, tracker.TrimIdleDocuments(1));
		Assert.IsNotNull(tracker.GetDocumentSnapshot(firstFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(secondFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(thirdFilePath));
	}

	[TestMethod]
	public void TrimIdleDocuments_RemovesAClosedRecordWithoutReturningItsSnapshot()
	{
		string firstFilePath = TestPaths.Script("first-closed.ext");
		string secondFilePath = TestPaths.Script("second-closed.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(firstFilePath, "return 1");
		tracker.Synchronize(secondFilePath, "return 2");

		// The restart marks both records closed locally and only the first one is opened again, so the server holds a copy of the first only.
		tracker.PrepareForRestart();
		Assert.IsNotNull(tracker.Synchronize(firstFilePath, "return 1"));

		IReadOnlyList<MirroredDocumentSnapshot> trimmedDocuments = tracker.TrimIdleDocuments(0);

		Assert.HasCount(1, trimmedDocuments);
		Assert.AreEqual(firstFilePath, trimmedDocuments[0].DocumentUri.LocalPath);
		Assert.IsNull(tracker.GetDocumentSnapshot(firstFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(secondFilePath));
	}

	[TestMethod]
	public void TrimIdleDocuments_NegativeMaxCount_ThrowsArgumentOutOfRangeException()
	{
		var tracker = new MirroredDocumentTracker();
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.TrimIdleDocuments(-1));
	}

	[TestMethod]
	public void TrimIdleDocuments_WhileRequestsHoldTheDocuments_EvictsEachOneOnlyAfterItsLeaseIsReleased()
	{
		var tracker = new MirroredDocumentTracker();
		var firstLease = new DocumentRequestLease();
		var secondLease = new DocumentRequestLease();
		var thirdLease = new DocumentRequestLease();

		string firstFilePath = TestPaths.Script("first-leased.ext");
		string secondFilePath = TestPaths.Script("second-leased.ext");
		string thirdFilePath = TestPaths.Script("third-leased.ext");

		tracker.Synchronize(filePath: firstFilePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: firstLease);
		tracker.Synchronize(filePath: secondFilePath, content: "return 2", leases: DocumentLeaseKinds.Request, requestLease: secondLease);
		tracker.Synchronize(filePath: thirdFilePath, content: "return 3", leases: DocumentLeaseKinds.Request, requestLease: thirdLease);

		// Three records exceed the limit of one, but none of them is idle.
		Assert.IsEmpty(tracker.TrimIdleDocuments(1));

		tracker.ReleaseRequestByLease(thirdLease);
		tracker.ReleaseRequestByLease(firstLease);

		// Two idle records exceed the limit, and the third was released first, so it is the older use.
		Assert.AreEqual(thirdFilePath, Assert.ContainsSingle(tracker.TrimIdleDocuments(1)).DocumentUri.LocalPath);
		Assert.IsEmpty(tracker.TrimIdleDocuments(1));

		tracker.ReleaseRequestByLease(secondLease);

		Assert.AreEqual(firstFilePath, Assert.ContainsSingle(tracker.TrimIdleDocuments(1)).DocumentUri.LocalPath);
		Assert.IsNotNull(tracker.GetDocumentSnapshot(secondFilePath));
	}

	[TestMethod]
	public void TrimIdleDocuments_ForAnIdleDocumentThatAnOpenLeaseHoldsAgain_KeepsIt()
	{
		var tracker = new MirroredDocumentTracker();

		string firstFilePath = TestPaths.Script("first-reopened.ext");
		string secondFilePath = TestPaths.Script("second-reopened.ext");

		tracker.Synchronize(firstFilePath, "return 1");
		tracker.Synchronize(secondFilePath, "return 2");
		tracker.Synchronize(firstFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		// The open lease makes the first record busy, so one idle record is within the limit.
		Assert.IsEmpty(tracker.TrimIdleDocuments(1));
		Assert.AreEqual(secondFilePath, Assert.ContainsSingle(tracker.TrimIdleDocuments(0)).DocumentUri.LocalPath);
		Assert.IsNotNull(tracker.GetDocumentSnapshot(firstFilePath));
	}

	[TestMethod]
	public void TrimIdleDocuments_ForRenamedDocuments_CountsEachRecordAtItsNewPath()
	{
		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		string idleFilePath = TestPaths.Script("idle-before.ext");
		string renamedIdleFilePath = TestPaths.Script("idle-after.ext");
		string busyFilePath = TestPaths.Script("busy-before.ext");
		string renamedBusyFilePath = TestPaths.Script("busy-after.ext");

		tracker.Synchronize(idleFilePath, "return 1");
		tracker.Synchronize(filePath: busyFilePath, content: "return 2", leases: DocumentLeaseKinds.Request, requestLease: requestLease);

		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, tracker.Rename(idleFilePath, renamedIdleFilePath).Outcome);
		Assert.AreEqual(MirroredDocumentRenameOutcome.Renamed, tracker.Rename(busyFilePath, renamedBusyFilePath).Outcome);

		// The renamed busy record still holds its lease, so only the renamed idle record is evictable.
		Assert.AreEqual(renamedIdleFilePath, Assert.ContainsSingle(tracker.TrimIdleDocuments(0)).DocumentUri.LocalPath);

		tracker.ReleaseRequestByLease(requestLease);

		Assert.AreEqual(renamedBusyFilePath, Assert.ContainsSingle(tracker.TrimIdleDocuments(0)).DocumentUri.LocalPath);
	}

	[TestMethod]
	public void Rename_SamePathWithNewContent_LeavesTrackedContentEqualToTheServerCopy()
	{
		string directoryPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MirroredDocumentTrackerTests"));
		string originalFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "test.ext"));
		string renamedFilePath = LocalPath.Normalize(Path.Combine(directoryPath, "TEST.ext"));

		var tracker = new MirroredDocumentTracker(TestOptions.CaseInsensitive.IdentityPolicy);
		tracker.Synchronize(originalFilePath, "return 1", leases: DocumentLeaseKinds.Open);

		MirroredDocumentRenameResult result = tracker.Rename(originalFilePath, renamedFilePath, "return 2");

		// A same-file rename mirrors nothing to the server, so the supplied content must not advance the tracked
		// record: the tracked text stays equal to the text the server received.
		Assert.AreEqual(MirroredDocumentRenameOutcome.DocumentsEquivalent, result.Outcome);
		Assert.IsNull(result.Directive);

		MirroredDocumentSnapshot? trackedDocument = tracker.GetDocumentSnapshot(originalFilePath);

		Assert.IsNotNull(trackedDocument);
		Assert.AreEqual("return 1", trackedDocument.Content);
		Assert.AreEqual(1, trackedDocument.Version);

		// A later synchronization still computes its incremental range against the content the server actually holds.
		DocumentSynchronizationDirective? changeRequest = tracker.Synchronize(originalFilePath, "return 2", includeChangeRange: true);

		Assert.IsNotNull(changeRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Change, changeRequest.Value.Kind);
		Assert.IsNotNull(changeRequest.Value.ChangeEdit);
		Assert.AreEqual("return 2", changeRequest.Value.Document.Content);
		Assert.AreEqual(2, changeRequest.Value.Document.Version);
	}

	[TestMethod]
	public void ReopenAfterRestart_ReopensTrackedDocumentAfterRestartPreparation()
	{
		string filePath = TestPaths.Script("guarded-reopen.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.PrepareForRestart();

		DocumentReopenDirective? reopen = tracker.ReopenAfterRestart(filePath);

		Assert.IsNotNull(reopen);
		Assert.AreEqual(DocumentSynchronizationKind.Open, reopen.Value.Synchronization.Kind);
		Assert.AreEqual("return 1", reopen.Value.Synchronization.Document.Content);
		Assert.IsTrue(reopen.Value.HostHoldsDocument);

		MirroredDocumentSnapshot? reopenedDocument = tracker.GetDocumentSnapshot(filePath);

		Assert.IsNotNull(reopenedDocument);
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenDocumentWasClosedDuringRestart_ReturnsNullAndKeepsItUntracked()
	{
		string filePath = TestPaths.Script("closed-during-restart.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.PrepareForRestart();

		Assert.AreEqual(DocumentCloseOutcome.Closed, tracker.Close(filePath).Outcome);

		Assert.IsNull(tracker.ReopenAfterRestart(filePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(filePath));
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenDocumentWasAlreadyReopenedDuringRestart_ReturnsNull()
	{
		string filePath = TestPaths.Script("already-reopened.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(filePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.PrepareForRestart();

		DocumentSynchronizationDirective? concurrentReopenRequest = tracker.Synchronize(filePath, "return 2", leases: DocumentLeaseKinds.Open);

		Assert.IsNotNull(concurrentReopenRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Open, concurrentReopenRequest.Value.Kind);

		Assert.IsNull(tracker.ReopenAfterRestart(filePath));

		MirroredDocumentSnapshot? trackedDocument = tracker.GetDocumentSnapshot(filePath);

		Assert.IsNotNull(trackedDocument);
		Assert.AreEqual("return 2", trackedDocument.Content);
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenOnlyRequestLeasesRemain_ReopensTheRecordWithoutAHostHold()
	{
		string filePath = TestPaths.Script("request-only.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: requestLease);

		// A record that only a request lease holds is replayed, because the request may retry on the new connection.
		Assert.AreEqual(filePath, Assert.ContainsSingle(tracker.PrepareForRestart()).DocumentUri.LocalPath);

		DocumentReopenDirective? reopen = tracker.ReopenAfterRestart(filePath);

		Assert.IsNotNull(reopen);
		Assert.AreEqual(DocumentSynchronizationKind.Open, reopen.Value.Synchronization.Kind);
		Assert.IsFalse(reopen.Value.HostHoldsDocument);

		// The server holds the document now, so the next synchronization of the request sends nothing.
		Assert.IsNull(tracker.Synchronize(filePath, "return 1"));
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenTheOnlyRequestLeaseWasReleasedMeanwhile_ReturnsNullAndKeepsTheRecordClosed()
	{
		string filePath = TestPaths.Script("request-released.ext");

		var tracker = new MirroredDocumentTracker();
		var requestLease = new DocumentRequestLease();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: requestLease);
		Assert.HasCount(1, tracker.PrepareForRestart());

		// The request finished while the restart was in flight, so nothing asks about the document any more.
		tracker.ReleaseRequestByLease(requestLease);

		Assert.IsNull(tracker.ReopenAfterRestart(filePath));
		Assert.IsEmpty(tracker.GetOpenDocuments());

		DocumentSynchronizationDirective? laterRequest = tracker.Synchronize(filePath, "return 1");

		Assert.IsNotNull(laterRequest);
		Assert.AreEqual(DocumentSynchronizationKind.Open, laterRequest.Value.Kind);
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenARequestLeaseAndAnOpenLeaseRemain_ReportsTheHostHold()
	{
		string filePath = TestPaths.Script("host-and-request.ext");

		var tracker = new MirroredDocumentTracker();

		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Open);
		tracker.Synchronize(filePath, content: "return 1", leases: DocumentLeaseKinds.Request, requestLease: new DocumentRequestLease());

		Assert.HasCount(1, tracker.PrepareForRestart());
		Assert.IsTrue(tracker.ReopenAfterRestart(filePath)?.HostHoldsDocument);
	}

	[TestMethod]
	public void ReopenAfterRestart_WhenDocumentIsUntracked_DoesNotCreateRecord()
	{
		string trackedFilePath = TestPaths.Script("tracked.ext");
		string untrackedFilePath = TestPaths.Script("untracked.ext");

		var tracker = new MirroredDocumentTracker();
		tracker.Synchronize(trackedFilePath, "return 1", leases: DocumentLeaseKinds.Open);
		tracker.PrepareForRestart();

		Assert.IsNull(tracker.ReopenAfterRestart(untrackedFilePath));
		Assert.IsNull(tracker.GetDocumentSnapshot(untrackedFilePath));
	}
}
