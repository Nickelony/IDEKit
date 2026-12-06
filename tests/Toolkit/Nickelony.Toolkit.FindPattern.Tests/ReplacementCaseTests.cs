using System.Globalization;

namespace Nickelony.Toolkit.FindPattern.Tests;

/// <summary>Covers the case shape that a replacement takes from the text it replaces.</summary>
[TestClass]
public sealed class ReplacementCaseTests
{
	[TestMethod]
	public void Apply_AnUpperCaseMatch_UpperCasesTheReplacement() => Assert.AreEqual("BAR", ReplacementCase.Apply("FOO", "bar"));

	[TestMethod]
	public void Apply_ALowerCaseMatch_LowerCasesTheReplacement() => Assert.AreEqual("bar", ReplacementCase.Apply("foo", "Bar"));

	[TestMethod]
	public void Apply_AMatchWithACapitalFirstLetter_CapitalizesTheReplacement() => Assert.AreEqual("Bar", ReplacementCase.Apply("Foo", "bar"));

	[TestMethod]
	public void Apply_AMixedMatchThatStartsLowerCase_KeepsTheReplacement() => Assert.AreEqual("Bar", ReplacementCase.Apply("fOo", "Bar"));

	[TestMethod]
	public void Apply_AMatchWithoutLettersOrAnEmptyReplacement_KeepsTheReplacement()
	{
		Assert.AreEqual("Bar", ReplacementCase.Apply("1_2", "Bar"));
		Assert.AreEqual(string.Empty, ReplacementCase.Apply("FOO", string.Empty));
	}

	[TestMethod]
	public void Apply_UnderTheTurkishCulture_UsesTheInvariantCasing()
	{
		CultureInfo originalCulture = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			Assert.AreEqual("IF", ReplacementCase.Apply("FOO", "if"));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[TestMethod]
	public void Apply_ANullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ReplacementCase.Apply(null!, "a"));
		Assert.ThrowsExactly<ArgumentNullException>(() => ReplacementCase.Apply("a", null!));
	}
}
