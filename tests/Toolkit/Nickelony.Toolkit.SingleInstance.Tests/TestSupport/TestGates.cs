namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>Takes the name of a test for the current process, as the owner that a test then talks to.</summary>
internal static class TestGates
{
	/// <summary>Acquires the name and returns the gate of the owner; any other outcome fails the test.</summary>
	internal static SingleInstanceGate Acquire(string appName, SingleInstanceGateOptions? options = null)
	{
		SingleInstanceAcquireResult result = SingleInstanceGate.Acquire(appName, options);

		Assert.AreEqual(SingleInstanceAcquireOutcome.Owner, result.Outcome, result.Exception?.ToString());
		Assert.IsNotNull(result.Gate);

		return result.Gate;
	}
}
