using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DiagnosticsRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Constructor_StoresDocumentUriAndText()
	{
		var request = new DiagnosticsRequest(DocumentUri, "document");

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual("document", request.DocumentText);
	}

	[TestMethod]
	public void Constructor_NullDocumentText_Throws()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticsRequest(DocumentUri, null!));
		Assert.AreEqual("documentText", exception.ParamName);
	}

	[TestMethod]
	public void Equality_SameDocumentText_AreEqual()
	{
		var first = new DiagnosticsRequest(DocumentUri, "document");
		var second = new DiagnosticsRequest(DocumentUri, "document");

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equality_DifferentDocumentText_AreNotEqual() =>
		Assert.AreNotEqual(new DiagnosticsRequest(DocumentUri, "document"), new DiagnosticsRequest(DocumentUri, "other"));

	[TestMethod]
	public void Equality_DifferentDocumentUri_AreNotEqual()
	{
		Assert.AreNotEqual(
			new DiagnosticsRequest(TestDocumentUris.Of("a.lua"), "document"),
			new DiagnosticsRequest(TestDocumentUris.Of("b.lua"), "document")
		);
	}
}
