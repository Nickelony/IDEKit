namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class EscapeRunProbeTests
{
	[TestMethod]
	public void IsEscaped_CountsAnOddRunImmediatelyBeforeTheToken()
	{
		Assert.IsTrue(IsEscaped("\\", '\\'));
		Assert.IsFalse(IsEscaped("\\\\", '\\'));
		Assert.IsTrue(IsEscaped("\\\\\\", '\\'));
	}

	[TestMethod]
	public void IsEscaped_StopsAtTheFirstCharacterOutsideTheRun()
	{
		// The run ends at the token: a character that is not the escape character ends it, so text
		// before the run does not change the answer, and the start of the text ends it too.
		Assert.IsFalse(IsEscaped("a", '\\'));
		Assert.IsFalse(IsEscaped("\\a", '\\'));
		Assert.IsTrue(IsEscaped("a\\", '\\'));
		Assert.IsFalse(IsEscaped(string.Empty, '\\'));
	}

	[TestMethod]
	public void IsEscaped_UsesTheSuppliedEscapeCharacter()
	{
		Assert.IsTrue(IsEscaped("~~~", '~'));
		Assert.IsFalse(IsEscaped("\\\\\\", '~'));
	}

	[TestMethod]
	public void Consume_EscapeCharacter_ContinuesTheRunAndAnyOtherCharacterEndsIt()
	{
		var probe = new EscapeRunProbe('\\');

		Assert.IsTrue(probe.Consume('\\'));
		Assert.IsTrue(probe.Consume('\\'));
		Assert.IsFalse(probe.Consume('a'));
		Assert.IsFalse(probe.IsEscaped, "a character outside the run is not counted");
	}

	[TestMethod]
	public void IsEscaped_BeforeAnyCharacterIsConsumed_IsFalse() => Assert.IsFalse(new EscapeRunProbe('\\').IsEscaped);

	[TestMethod]
	public void DefaultInstance_CountsTheNulCharacter()
	{
		EscapeRunProbe probe = default;

		Assert.IsFalse(probe.Consume('\\'));
		Assert.IsTrue(probe.Consume('\0'));
		Assert.IsTrue(probe.IsEscaped);
	}

	private static bool IsEscaped(string precedingText, char escapeCharacter)
	{
		var probe = new EscapeRunProbe(escapeCharacter);
		int index = precedingText.Length - 1;

		while (index >= 0 && probe.Consume(precedingText[index]))
			index--;

		return probe.IsEscaped;
	}
}
