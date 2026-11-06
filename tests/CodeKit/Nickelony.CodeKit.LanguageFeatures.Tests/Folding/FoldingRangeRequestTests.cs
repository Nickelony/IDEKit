using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FoldingRangeRequestTests
{
	private const string DocumentId = "doc.lua";

	[TestMethod]
	public void Constructor_StoresTheDocumentIdAndTheText()
	{
		var request = new FoldingRangeRequest(DocumentId, "document");

		Assert.AreEqual(DocumentId, request.DocumentId);
		Assert.AreEqual("document", request.DocumentText);
	}

	[TestMethod]
	public void Constructor_EmptyText_IsAccepted() => Assert.AreEqual(string.Empty, new FoldingRangeRequest(DocumentId, string.Empty).DocumentText);

	[TestMethod]
	public void Constructor_NullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingRangeRequest(DocumentId, null!));

	[TestMethod]
	public void Equality_ComparesTheDocumentIdAndTheText()
	{
		var request = new FoldingRangeRequest(DocumentId, "document");

		Assert.AreEqual(request, new FoldingRangeRequest(DocumentId, "document"));
		Assert.AreEqual(request.GetHashCode(), new FoldingRangeRequest(DocumentId, "document").GetHashCode());
		Assert.AreNotEqual(request, new FoldingRangeRequest(DocumentId, "other"));
		Assert.AreNotEqual(request, new FoldingRangeRequest("other.lua", "document"));
	}
}
