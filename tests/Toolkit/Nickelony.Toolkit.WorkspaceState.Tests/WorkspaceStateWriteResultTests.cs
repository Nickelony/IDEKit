using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>Covers the answer of a write result to whether the write or the update did what it was asked to.</summary>
[TestClass]
public sealed class WorkspaceStateWriteResultTests
{
	private static readonly JsonTypeInfo<FakeEntriesDocument> s_typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[DataRow(WorkspaceStateWriteOutcome.Written, true)]
	[DataRow(WorkspaceStateWriteOutcome.Unchanged, true)]
	[DataRow(WorkspaceStateWriteOutcome.Unknown, false)]
	[DataRow(WorkspaceStateWriteOutcome.Failed, false)]
	[DataRow(WorkspaceStateWriteOutcome.Canceled, false)]
	[DataRow(WorkspaceStateWriteOutcome.PublishStateUnknown, false)]
	[DataRow(WorkspaceStateWriteOutcome.Undecodable, false)]
	public void Succeeded_IsTrueForWrittenAndUnchangedOnly(WorkspaceStateWriteOutcome outcome, bool expected) =>
		Assert.AreEqual(expected, new WorkspaceStateWriteResult(outcome).Succeeded);

	[TestMethod]
	public void Succeeded_CoversEveryOutcomeOfTheEnum()
	{
		WorkspaceStateWriteOutcome[] succeeding = [WorkspaceStateWriteOutcome.Written, WorkspaceStateWriteOutcome.Unchanged];

		foreach (WorkspaceStateWriteOutcome outcome in Enum.GetValues<WorkspaceStateWriteOutcome>())
			Assert.AreEqual(succeeding.Contains(outcome), new WorkspaceStateWriteResult(outcome).Succeeded, outcome.ToString());
	}

	[TestMethod]
	public async Task Succeeded_FollowsTheOutcomeOfAWriteAndOfAnUpdateThatChangesNothing()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: LocalPathComparisonPolicy.ForCurrentPlatform
		);

		WorkspaceStateWriteResult written = await store.UpdateAsync(
			fileName: "entries.json",
			typeInfo: s_typeInfo,
			update: current => FakeEntriesDocument.With(current, "a", 1),
			cancellationToken: TestContext.CancellationToken
		);

		WorkspaceStateWriteResult unchanged = await store.UpdateAsync(
			fileName: "entries.json",
			typeInfo: s_typeInfo,
			update: static _ => null,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.IsTrue(written.Succeeded);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Unchanged, unchanged.Outcome);
		Assert.IsTrue(unchanged.Succeeded);
	}
}
