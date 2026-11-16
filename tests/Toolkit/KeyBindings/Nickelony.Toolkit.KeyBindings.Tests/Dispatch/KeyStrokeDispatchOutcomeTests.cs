namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>Pins the values of the dispatch outcome, which a host may have stored or compared as numbers.</summary>
[TestClass]
public sealed class KeyStrokeDispatchOutcomeTests
{
	[TestMethod]
	public void Values_AreNotHandledPendingDispatchedAndAbandonedFromZero()
	{
		(KeyStrokeDispatchOutcome Outcome, int Value)[] expected =
		[
			(KeyStrokeDispatchOutcome.NotHandled, 0),
			(KeyStrokeDispatchOutcome.Pending, 1),
			(KeyStrokeDispatchOutcome.Dispatched, 2),
			(KeyStrokeDispatchOutcome.Abandoned, 3),
		];

		foreach ((KeyStrokeDispatchOutcome outcome, int value) in expected)
			Assert.AreEqual(value, (int)outcome);

		Assert.HasCount(4, Enum.GetNames<KeyStrokeDispatchOutcome>());
	}
}
