using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentSymbolRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Constructor_StoresTheDocumentAndItsText()
	{
		var request = new DocumentSymbolRequest(DocumentUri, "document");

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual("document", request.DocumentText);
	}

	[TestMethod]
	public void Constructor_NullDocumentText_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSymbolRequest(DocumentUri, null!));

	[TestMethod]
	public void Constructor_NullDocumentUri_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new DocumentSymbolRequest(null!, "document"));

	[TestMethod]
	public void Equality_ComparesTheDocumentAndItsText()
	{
		var first = new DocumentSymbolRequest(DocumentUri, "document");
		var second = new DocumentSymbolRequest(DocumentUri, "document");
		var different = new DocumentSymbolRequest(DocumentUri, "other");

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
		Assert.AreNotEqual(first, different);
	}
}
