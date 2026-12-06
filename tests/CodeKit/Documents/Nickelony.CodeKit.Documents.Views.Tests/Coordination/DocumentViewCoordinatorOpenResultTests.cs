using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Pins the success test of the coordinator's open result.</summary>
[TestClass]
public sealed class DocumentViewCoordinatorOpenResultTests
{
	[TestMethod]
	public void Succeeded_IsOpenedOrAlreadyOpen_AndNothingElse()
	{
		foreach (DocumentViewCoordinatorOpenOutcome outcome in Enum.GetValues<DocumentViewCoordinatorOpenOutcome>())
		{
			bool expected = outcome is DocumentViewCoordinatorOpenOutcome.Opened or DocumentViewCoordinatorOpenOutcome.AlreadyOpen;

			Assert.AreEqual(expected, new DocumentViewCoordinatorOpenResult(outcome, Snapshot: null).Succeeded, outcome.ToString());
		}
	}

	[TestMethod]
	public void Succeeded_IsTrueForAlreadyOpenWithNoSnapshot_SoAHostThatReadsTheSnapshotChecksItToo()
	{
		// An already-registered view whose document the store no longer tracks reports AlreadyOpen with no snapshot.
		var result = new DocumentViewCoordinatorOpenResult(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, Snapshot: null);

		Assert.IsTrue(result.Succeeded);
		Assert.IsNull(result.Snapshot);
	}
}
