using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FoldingRangeRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Constructor_StoresTheDocumentUriAndTheText()
	{
		var request = new FoldingRangeRequest(DocumentUri, "document");

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual("document", request.DocumentText);
	}

	[TestMethod]
	public void Constructor_EmptyText_IsAccepted() => Assert.AreEqual(string.Empty, new FoldingRangeRequest(DocumentUri, string.Empty).DocumentText);

	[TestMethod]
	public void Constructor_NullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingRangeRequest(DocumentUri, null!));

	[TestMethod]
	public void Equality_ComparesTheDocumentUriAndTheText()
	{
		var request = new FoldingRangeRequest(DocumentUri, "document");

		Assert.AreEqual(request, new FoldingRangeRequest(DocumentUri, "document"));
		Assert.AreEqual(request.GetHashCode(), new FoldingRangeRequest(DocumentUri, "document").GetHashCode());
		Assert.AreNotEqual(request, new FoldingRangeRequest(DocumentUri, "other"));
		Assert.AreNotEqual(request, new FoldingRangeRequest(TestDocumentUris.Of("other.lua"), "document"));
	}
}
