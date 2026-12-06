using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Pins the verdict members of an apply result.</summary>
[TestClass]
public sealed class WorkspaceEditApplyResultTests
{
	private static WorkspaceEditApplyResult ResultOf(WorkspaceEditApplyOutcome outcome)
	{
		return new WorkspaceEditApplyResult(
			new WorkspaceEditPlan(targets: [], issues: []),
			Replacement: null,
			new Dictionary<DocumentUri, DocumentViewSynchronizationResult>()
		)
		{
			Outcome = outcome,
		};
	}

	[TestMethod]
	public void Succeeded_IsTrueForApplied_AndForNoOtherOutcome()
	{
		foreach (WorkspaceEditApplyOutcome outcome in Enum.GetValues<WorkspaceEditApplyOutcome>())
			Assert.AreEqual(outcome == WorkspaceEditApplyOutcome.Applied, ResultOf(outcome).Succeeded, outcome.ToString());
	}

	[TestMethod]
	public void AResultNoApplierBuilt_ReportsUnknown_SoItNeverReadsAsASuccess()
	{
		var result = new WorkspaceEditApplyResult(
			new WorkspaceEditPlan(targets: [], issues: []),
			Replacement: null,
			new Dictionary<DocumentUri, DocumentViewSynchronizationResult>()
		);

		Assert.AreEqual(WorkspaceEditApplyOutcome.Unknown, result.Outcome);
		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Failure);
	}
}
