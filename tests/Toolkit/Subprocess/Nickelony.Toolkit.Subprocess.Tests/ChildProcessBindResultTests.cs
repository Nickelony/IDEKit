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
		Assert.IsNull(first.Message);
		Assert.IsNull(first.Exception);
	}

	[TestMethod]
	public void NotGuarded_IsOneSharedResultWithTheNotGuardedOutcome()
	{
		ChildProcessBindResult first = ChildProcessBindResult.NotGuarded;
		ChildProcessBindResult second = ChildProcessBindResult.NotGuarded;

		Assert.AreSame(first, second);
		Assert.AreEqual(ChildProcessBindOutcome.NotGuarded, first.Outcome);
		Assert.IsNull(first.Message);
		Assert.IsNull(first.Exception);
	}

	[TestMethod]
	public void AFailedResult_KeepsItsMessageAndItsException()
	{
		var cause = new InvalidOperationException("refused");

		var result = new ChildProcessBindResult
		{
			Outcome = ChildProcessBindOutcome.Failed,
			Message = "The job refused the process.",
			Exception = cause,
		};

		Assert.AreEqual("The job refused the process.", result.Message);
		Assert.AreSame(cause, result.Exception);
	}
}
