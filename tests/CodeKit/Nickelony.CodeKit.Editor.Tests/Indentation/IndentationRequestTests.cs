namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class IndentationRequestTests
{
	[TestMethod]
	public void IndentationRequest_Default_CarriesNullTextAndDisabledSmartIndent()
	{
		// A default instance carries null text members even though they are annotated non-nullable;
		// hosts always construct the request from live line text.
		var request = default(IndentationRequest);

		Assert.IsNull(request.PreviousLineText);
		Assert.IsNull(request.CurrentLineText);
		Assert.IsNull(request.IndentationUnit);
		Assert.IsFalse(request.UseSmartIndent);
	}
}
