namespace Nickelony.Toolkit.Localization.Tests;

[TestClass]
public sealed class CompositeFormatValidationTests
{
	[TestMethod]
	public void Require_AFormatThatUsesFewerArgumentsThanTheCallSupplies_ReturnsTheTextUnchanged()
	{
		Assert.AreEqual("{0} of {1}", CompositeFormatValidation.Require("{0} of {1}", "Counter", 2));
		Assert.AreEqual("{1} only", CompositeFormatValidation.Require("{1} only", "Counter", 2));
		Assert.AreEqual("no placeholder", CompositeFormatValidation.Require("no placeholder", "Counter", 2));
		Assert.AreEqual("{0:N0} items", CompositeFormatValidation.Require("{0:N0} items", "Counter", 1));
	}

	[TestMethod]
	public void Require_AnIndexAtOrPastTheArgumentCount_ThrowsAnArgumentExceptionNamingTheParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Require("{1} of {0}", "Counter", 1));

		Assert.AreEqual("Counter", exception.ParamName);
		Assert.IsInstanceOfType<FormatException>(exception.InnerException);
	}

	[TestMethod]
	public void Require_AnUnclosedBrace_ThrowsAnArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Require("{0", "Counter", 1));

	[TestMethod]
	public void Require_NoArguments_RefusesEveryPlaceholder()
	{
		Assert.AreEqual("plain", CompositeFormatValidation.Require("plain", "Text", 0));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.Require("{0}", "Text", 0));
	}

	[TestMethod]
	public void Require_ANegativeCount_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompositeFormatValidation.Require("{0}", "Text", -1));

	[TestMethod]
	public void Require_ANullTextOrName_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.Require(null!, "Text", 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.Require("{0}", null!, 1));
	}
}
