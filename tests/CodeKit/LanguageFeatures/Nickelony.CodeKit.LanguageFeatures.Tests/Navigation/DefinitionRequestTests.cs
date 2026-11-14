using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Testing;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DefinitionRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Request_StoresSnapshotSymbolAndDiscriminator()
	{
		var discriminator = new TestDiscriminator("section");
		var request = new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", discriminator);

		Assert.AreEqual("document", request.DocumentText);
		Assert.AreEqual("objectName", request.SymbolName);
		Assert.AreSame(discriminator, request.Discriminator);
	}

	[TestMethod]
	public void Request_SymbolOffset_IsOptionalAndStored()
	{
		Assert.IsNull(new DefinitionRequest(DocumentUri, "document", "objectName").SymbolOffset);
		Assert.AreEqual(4, new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: 4).SymbolOffset);
		Assert.AreEqual(8, new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: 8).SymbolOffset);
	}

	[TestMethod]
	public void Request_SymbolOffsetOutsideTheDocument_Throws()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: 9)
		);

		Assert.AreEqual("symbolOffset", exception.ParamName);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: -1)
		);
	}

	[TestMethod]
	public void Request_Equality_ComparesTheSymbolOffset()
	{
		Assert.AreNotEqual(
			new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: 1),
			new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", symbolOffset: 2)
		);
	}

	[TestMethod]
	public void Request_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new DefinitionRequest(DocumentUri, null!, "objectName"));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DefinitionRequest(DocumentUri, "document", null!));
	}

	[TestMethod]
	public void Request_WithoutDiscriminator_LeavesDiscriminatorNull()
	{
		var request = new DefinitionRequest(DocumentUri, "document", "objectName");
		Assert.IsNull(request.Discriminator);
	}

	[TestMethod]
	public void Request_BlankSymbolName_IsCanonicalizedToTheNoSymbolState()
	{
		var request = new DefinitionRequest(DocumentUri, "document", "   ");
		Assert.AreEqual(string.Empty, request.SymbolName);
	}

	[TestMethod]
	public void Request_PaddedSymbolName_IsTrimmed()
	{
		var request = new DefinitionRequest(DocumentUri, "document", "  objectName  ");
		Assert.AreEqual("objectName", request.SymbolName);
	}

	[TestMethod]
	public void Request_Equality_ComparesEveryComponent()
	{
		var request = new DefinitionRequest(DocumentUri, "document", "objectName");

		Assert.AreEqual(request, new DefinitionRequest(DocumentUri, "document", "objectName"));
		Assert.AreNotEqual(request, new DefinitionRequest(DocumentUri, "document", "otherName"));
		Assert.AreNotEqual(request, new DefinitionRequest(DocumentUri, "other", "objectName"));
	}

	[TestMethod]
	public void Request_ValueEqualDiscriminators_CompareEqual()
	{
		var request = new DefinitionRequest(
			DocumentUri,
			documentText: "document",
			symbolName: "objectName",
			discriminator: new TestDiscriminator("section")
		);

		var equal = new DefinitionRequest(
			DocumentUri,
			documentText: "document",
			symbolName: "objectName",
			discriminator: new TestDiscriminator("section")
		);

		Assert.AreEqual(request, equal);

		Assert.AreNotEqual(
			request,
			new DefinitionRequest(DocumentUri, documentText: "document", symbolName: "objectName", discriminator: new TestDiscriminator("other"))
		);
	}
}
