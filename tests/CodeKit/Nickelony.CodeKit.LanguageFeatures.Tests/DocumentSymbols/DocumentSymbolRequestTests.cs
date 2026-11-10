using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentSymbolRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Constructor_StoresDocumentTextAndFilterText()
	{
		var request = new DocumentSymbolRequest(DocumentUri, "document", "filter");

		Assert.AreEqual("document", request.DocumentText);
		Assert.AreEqual("filter", request.FilterText);
	}

	[TestMethod]
	public void Constructor_EmptyFilterText_IsAccepted()
	{
		var request = new DocumentSymbolRequest(DocumentUri, "document", string.Empty);
		Assert.AreEqual(string.Empty, request.FilterText);
	}

	[TestMethod]
	public void Constructor_NullDocumentText_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSymbolRequest(DocumentUri, null!, "filter"));

	[TestMethod]
	public void Constructor_NullFilter_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSymbolRequest(DocumentUri, "document", null!));

	[TestMethod]
	public void Equality_ComparesDocumentTextAndFilter()
	{
		var first = new DocumentSymbolRequest(DocumentUri, "document", "filter");
		var second = new DocumentSymbolRequest(DocumentUri, "document", "filter");
		var different = new DocumentSymbolRequest(DocumentUri, "document", "other");

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
		Assert.AreNotEqual(first, different);
	}
}
