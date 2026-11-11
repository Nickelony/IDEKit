using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Verifies the construction leases and convenience members of the view-synchronization result records that the coordinator composes for its callers.
/// </summary>
[TestClass]
public sealed class DocumentViewSynchronizationTests
{
	[TestMethod]
	public void Issue_NullViewId_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentViewSynchronizationIssue(null!));

	[TestMethod]
	public void Issue_WithoutAKind_ReportsUnknown() =>
		Assert.AreEqual(DocumentViewSynchronizationIssueKind.Unknown, new DocumentViewSynchronizationIssue("a").Kind);

	[TestMethod]
	public void Factories_NormalizeTheIssues_KeepTheKindOfTheKeptEntry()
	{
		var failure = new DocumentOperationFailure("code", "message");

		var result = DocumentViewSynchronizationResult.Blocked([
			new DocumentViewSynchronizationIssue("a") { Kind = DocumentViewSynchronizationIssueKind.PendingEdits },
			new DocumentViewSynchronizationIssue("a", failure) { Kind = DocumentViewSynchronizationIssueKind.Failed },
		]);

		Assert.AreEqual(DocumentViewSynchronizationIssueKind.Failed, result.Issues.Single().Kind);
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
			new DocumentViewSynchronizationIssue("b"),
			new DocumentViewSynchronizationIssue("a"),
			new DocumentViewSynchronizationIssue("b", failure),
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
