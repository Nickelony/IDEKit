using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FormattingRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Constructor_StoresTheRequestValues()
	{
		var options = new FormattingOptions { TabSize = 8, InsertSpaces = true };
		var request = new FormattingRequest(DocumentUri, "content", options);

		Assert.AreEqual("content", request.DocumentText);
		Assert.AreSame(options, request.Options);
	}

	[TestMethod]
	public void Constructor_NullArguments_Throw()
	{
		var options = new FormattingOptions { TabSize = 4, InsertSpaces = true };

		Assert.ThrowsExactly<ArgumentNullException>(() => new FormattingRequest(DocumentUri, null!, options));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FormattingRequest(DocumentUri, "content", null!));
	}
}
