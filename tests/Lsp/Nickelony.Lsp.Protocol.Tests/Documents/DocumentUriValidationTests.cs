namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class DocumentUriValidationTests
{
	[TestMethod]
	public void ValidateText_UriWithText_ReturnsItUnchanged() =>
		Assert.AreEqual("file:///workspace/a.lua", DocumentUriValidation.ValidateText("file:///workspace/a.lua"));

	[TestMethod]
	public void ValidateText_NullUri_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentUriValidation.ValidateText(null));

	[TestMethod]
	[DataRow("", DisplayName = "Empty URI is rejected")]
	[DataRow("   ", DisplayName = "Blank URI is rejected")]
	public void ValidateText_BlankUri_ThrowsArgumentException(string uri) =>
		Assert.ThrowsExactly<ArgumentException>(() => DocumentUriValidation.ValidateText(uri));
}
