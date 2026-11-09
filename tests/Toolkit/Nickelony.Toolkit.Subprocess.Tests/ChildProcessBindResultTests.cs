namespace Nickelony.Toolkit.Subprocess.Tests;

[TestClass]
public sealed class ChildProcessBindResultTests
{
	[TestMethod]
	public void Bound_IsOneSharedResultWithTheBoundOutcome()
	{
		ChildProcessBindResult first = ChildProcessBindResult.Bound;
		ChildProcessBindResult second = ChildProcessBindResult.Bound;

		Assert.AreSame(first, second);
		Assert.AreEqual(ChildProcessBindOutcome.Bound, first.Outcome);
		Assert.IsNull(first.FailureReason);
		Assert.IsNull(first.Exception);
	}

	[TestMethod]
	public void NotGuarded_IsOneSharedResultWithTheNotGuardedOutcome()
	{
		ChildProcessBindResult first = ChildProcessBindResult.NotGuarded;
		ChildProcessBindResult second = ChildProcessBindResult.NotGuarded;

		Assert.AreSame(first, second);
		Assert.AreEqual(ChildProcessBindOutcome.NotGuarded, first.Outcome);
		Assert.IsNull(first.FailureReason);
		Assert.IsNull(first.Exception);
	}

	[TestMethod]
	public void AFailedResult_KeepsItsReasonAndItsException()
	{
		var cause = new InvalidOperationException("refused");

		var result = new ChildProcessBindResult
		{
			Outcome = ChildProcessBindOutcome.Failed,
			FailureReason = "The job refused the process.",
			Exception = cause,
		};

		Assert.AreEqual("The job refused the process.", result.FailureReason);
		Assert.AreSame(cause, result.Exception);
	}

	[TestMethod]
	[DataRow(ChildProcessBindOutcome.Unknown, 0)]
	[DataRow(ChildProcessBindOutcome.Bound, 1)]
	[DataRow(ChildProcessBindOutcome.NotGuarded, 2)]
	[DataRow(ChildProcessBindOutcome.Failed, 3)]
	public void TheOutcomeValues_AreStable(ChildProcessBindOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);
}
