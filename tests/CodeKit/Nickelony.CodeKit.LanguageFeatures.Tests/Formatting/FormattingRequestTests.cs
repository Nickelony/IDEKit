using Nickelony.CodeKit.LanguageFeatures.Formatting;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FormattingRequestTests
{
	private const string DocumentId = "doc.lua";

	[TestMethod]
	public void Constructor_StoresTheRequestValues()
	{
		var options = new FormattingOptions { TabSize = 8, InsertSpaces = true };
		var request = new FormattingRequest(DocumentId, "content", options);

		Assert.AreEqual("content", request.DocumentText);
		Assert.AreSame(options, request.Options);
	}

	[TestMethod]
	public void Constructor_NullArguments_Throw()
	{
		var options = new FormattingOptions { TabSize = 4, InsertSpaces = true };

		Assert.ThrowsExactly<ArgumentNullException>(() => new FormattingRequest(DocumentId, null!, options));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FormattingRequest(DocumentId, "content", null!));
	}
}
