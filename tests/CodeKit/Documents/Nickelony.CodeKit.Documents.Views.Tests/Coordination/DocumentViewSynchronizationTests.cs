using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Verifies the construction leases and convenience members of the view-synchronization result records
/// that the coordinator composes for its callers.
/// </summary>
[TestClass]
public sealed class DocumentViewSynchronizationTests
{
	[TestMethod]
	public void Issue_NullViewId_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentViewSynchronizationIssue(null!, DocumentViewSynchronizationIssueKind.Failed));

	[TestMethod]
	[DataRow(DocumentViewSynchronizationIssueKind.Unknown)]
	[DataRow((DocumentViewSynchronizationIssueKind)99)]
	public void Issue_UnknownOrUndefinedKind_ThrowsArgumentOutOfRangeException(DocumentViewSynchronizationIssueKind kind) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DocumentViewSynchronizationIssue("a", kind));

	[TestMethod]
	[DataRow(DocumentViewSynchronizationIssueKind.Failed)]
	[DataRow(DocumentViewSynchronizationIssueKind.PendingEdits)]
	[DataRow(DocumentViewSynchronizationIssueKind.Conflict)]
	[DataRow(DocumentViewSynchronizationIssueKind.Attached)]
	public void Issue_DefinedKind_IsReportedAsGiven(DocumentViewSynchronizationIssueKind kind) =>
		Assert.AreEqual(kind, new DocumentViewSynchronizationIssue("a", kind).Kind);

	[TestMethod]
	[DataRow(
		DocumentViewSynchronizationIssueKind.PendingEdits,
		DocumentViewSynchronizationIssueKind.Failed,
		DocumentViewSynchronizationIssueKind.PendingEdits
	)]
	[DataRow(
		DocumentViewSynchronizationIssueKind.Failed,
		DocumentViewSynchronizationIssueKind.PendingEdits,
		DocumentViewSynchronizationIssueKind.PendingEdits
	)]
	[DataRow(
		DocumentViewSynchronizationIssueKind.Conflict,
		DocumentViewSynchronizationIssueKind.PendingEdits,
		DocumentViewSynchronizationIssueKind.Conflict
	)]
	[DataRow(
		DocumentViewSynchronizationIssueKind.PendingEdits,
		DocumentViewSynchronizationIssueKind.Conflict,
		DocumentViewSynchronizationIssueKind.Conflict
	)]
	[DataRow(
		DocumentViewSynchronizationIssueKind.Conflict,
		DocumentViewSynchronizationIssueKind.Failed,
		DocumentViewSynchronizationIssueKind.Conflict
	)]
	[DataRow(DocumentViewSynchronizationIssueKind.Attached, DocumentViewSynchronizationIssueKind.Failed, DocumentViewSynchronizationIssueKind.Failed)]
	public void Factories_NormalizeTheIssues_KeepTheKindThatTakesPrecedenceOverTheFailure(
		DocumentViewSynchronizationIssueKind first,
		DocumentViewSynchronizationIssueKind second,
		DocumentViewSynchronizationIssueKind expected
	)
	{
		var failure = new DocumentOperationFailure("code", "message");

		var result = DocumentViewSynchronizationResult.Blocked([
			new DocumentViewSynchronizationIssue("a", first, first == DocumentViewSynchronizationIssueKind.Failed ? failure : null),
			new DocumentViewSynchronizationIssue("a", second, second == DocumentViewSynchronizationIssueKind.Failed ? failure : null),
		]);

		Assert.AreEqual(expected, result.Issues.Single().Kind);
	}

	[TestMethod]
	public void Factories_NormalizeTheIssues_OfOneKindKeepTheEntryWithAFailure()
	{
		var failure = new DocumentOperationFailure("code", "message");

		var result = DocumentViewSynchronizationResult.Unsynchronized([
			DocumentViewSynchronizationIssue.FailedView("a"),
			DocumentViewSynchronizationIssue.FailedView("a", failure),
		]);

		Assert.AreSame(failure, result.Issues.Single().Failure);
	}

	[TestMethod]
	public void Factories_NullIssues_ThrowArgumentNullException()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewSynchronizationResult.Blocked(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentViewSynchronizationResult.Unsynchronized(null!));
	}

	[TestMethod]
	public void Factories_NormalizeTheIssues_ByViewIdKeepingTheEntryWithAFailure()
	{
		var failure = new DocumentOperationFailure("code", "message");

		var result = DocumentViewSynchronizationResult.Unsynchronized([
			DocumentViewSynchronizationIssue.FailedView("b"),
			DocumentViewSynchronizationIssue.FailedView("a"),
			DocumentViewSynchronizationIssue.FailedView("b", failure),
		]);

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Unsynchronized, result.Outcome);
		Assert.AreSequenceEqual(["a", "b"], result.Issues.Select(issue => issue.ViewId));
		Assert.AreSame(failure, result.Issues[1].Failure);
		Assert.AreEqual(DocumentViewSynchronizationOutcome.Blocked, DocumentViewSynchronizationResult.Blocked([]).Outcome);
	}

	[TestMethod]
	public void Synchronized_HasNoIssues()
	{
		DocumentViewSynchronizationResult result = DocumentViewSynchronizationResult.Synchronized;

		Assert.AreEqual(DocumentViewSynchronizationOutcome.Synchronized, result.Outcome);
		Assert.IsEmpty(result.Issues);
	}
}
