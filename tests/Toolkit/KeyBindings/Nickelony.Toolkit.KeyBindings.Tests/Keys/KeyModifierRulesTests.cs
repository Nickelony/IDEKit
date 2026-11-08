namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class KeyModifierRulesTests
{
	[TestMethod]
	public void CanonicalOrder_NamesEveryDefinedModifierOnce()
	{
		KeyModifiers combined = KeyModifiers.None;

		foreach (KeyModifiers modifier in KeyModifierRules.CanonicalOrder)
		{
			Assert.AreEqual(KeyModifiers.None, combined & modifier, $"{modifier} appears twice.");
			combined |= modifier;
		}

		Assert.AreEqual(KeyModifierRules.All, combined);
	}

	[TestMethod]
	[DataRow(KeyModifiers.Alt)]
	[DataRow(KeyModifiers.Control)]
	[DataRow(KeyModifiers.Shift)]
	[DataRow(KeyModifiers.Meta)]
	public void IsSingleDefinedModifier_ForOneDefinedFlag_ReturnsTrue(KeyModifiers modifier) =>
		Assert.IsTrue(KeyModifierRules.IsSingleDefinedModifier(modifier));

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow((KeyModifiers)16)]
	[DataRow((KeyModifiers)(-1))]
	public void IsSingleDefinedModifier_ForNoneACombinationOrAnUndefinedBit_ReturnsFalse(KeyModifiers modifier) =>
		Assert.IsFalse(KeyModifierRules.IsSingleDefinedModifier(modifier));
}
