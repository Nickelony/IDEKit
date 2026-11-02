namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Pins the values of the dispatch outcome, which a host may have stored or compared as numbers.</summary>
[TestClass]
public sealed class KeyStrokeDispatchOutcomeTests
{
	[TestMethod]
	public void Values_AreNotHandledPendingAndDispatchedFromZero()
	{
		(KeyStrokeDispatchOutcome Outcome, int Value)[] expected =
		[
			(KeyStrokeDispatchOutcome.NotHandled, 0),
			(KeyStrokeDispatchOutcome.Pending, 1),
			(KeyStrokeDispatchOutcome.Dispatched, 2),
		];

		foreach ((KeyStrokeDispatchOutcome outcome, int value) in expected)
			Assert.AreEqual(value, (int)outcome);

		Assert.HasCount(3, Enum.GetNames<KeyStrokeDispatchOutcome>());
	}
}
