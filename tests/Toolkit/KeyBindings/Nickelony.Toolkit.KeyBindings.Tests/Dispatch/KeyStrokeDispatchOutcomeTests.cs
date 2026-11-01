namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Pins the values of the dispatch outcome, which a host may have stored or compared as numbers.</summary>
[TestClass]
public sealed class KeyStrokeDispatchOutcomeTests
{
	[TestMethod]
	public void Values_AreNotHandledPendingAndDispatchedFromZero()
	{
		Assert.AreEqual(0, (int)KeyStrokeDispatchOutcome.NotHandled);
		Assert.AreEqual(1, (int)KeyStrokeDispatchOutcome.Pending);
		Assert.AreEqual(2, (int)KeyStrokeDispatchOutcome.Dispatched);
		Assert.HasCount(3, Enum.GetValues<KeyStrokeDispatchOutcome>());
	}
}
