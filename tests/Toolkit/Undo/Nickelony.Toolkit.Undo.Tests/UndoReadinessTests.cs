namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoReadinessTests
{
	[TestMethod]
	public void Default_IsReady()
	{
		UndoReadiness readiness = default;

		Assert.AreEqual(UndoReadinessKind.Ready, readiness.Kind);
		Assert.AreEqual(UndoReadiness.Ready, readiness);
		Assert.IsNull(readiness.Reason);
	}

	[TestMethod]
	public void Blocked_And_Obsolete_CarryTheirReason()
	{
		UndoReadiness blocked = UndoReadiness.Blocked("The path exists.");
		UndoReadiness obsolete = UndoReadiness.Obsolete("The item is gone.");

		Assert.AreEqual(UndoReadinessKind.Blocked, blocked.Kind);
		Assert.AreEqual("The path exists.", blocked.Reason);
		Assert.AreEqual(UndoReadinessKind.Obsolete, obsolete.Kind);
		Assert.AreEqual("The item is gone.", obsolete.Reason);
	}

	[TestMethod]
	public void Blocked_And_Obsolete_RejectAnEmptyReason()
	{
		Assert.ThrowsExactly<ArgumentException>(() => UndoReadiness.Blocked(""));
		Assert.ThrowsExactly<ArgumentException>(() => UndoReadiness.Obsolete("  "));
		Assert.ThrowsExactly<ArgumentNullException>(() => UndoReadiness.Obsolete(null!));
	}

	[TestMethod]
	public void RefusedException_CarriesTheReadinessAndItsReasonAsTheMessage()
	{
		UndoReadiness readiness = UndoReadiness.Blocked("The path exists.");
		UndoRefusedException exception = new(readiness);

		Assert.AreEqual(readiness, exception.Readiness);
		Assert.AreEqual("The path exists.", exception.Message);
	}

	[TestMethod]
	public void RefusedException_RejectsAReadyAnswer() =>
		Assert.ThrowsExactly<ArgumentException>(() => new UndoRefusedException(UndoReadiness.Ready));

	[TestMethod]
	public void RunCompletedEventArgs_RejectsNullArguments()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		UndoResult result = new(UndoOutcome.Applied, "a", null);

		Assert.ThrowsExactly<ArgumentNullException>(() => new RunCompletedEventArgs(null!, isRedo: false, result));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RunCompletedEventArgs(history, isRedo: false, null!));
	}
}
