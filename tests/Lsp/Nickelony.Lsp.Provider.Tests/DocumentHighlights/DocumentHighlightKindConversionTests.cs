using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentHighlightKindConversionTests
{
	[TestMethod]
	public void FromProtocol_MapsEachNumberedKindToTheMemberOfTheSameName()
	{
		Assert.AreEqual(DocumentHighlightKind.Text, DocumentHighlightKindConversion.FromProtocol(Protocol.DocumentHighlightKind.Text));
		Assert.AreEqual(DocumentHighlightKind.Read, DocumentHighlightKindConversion.FromProtocol(Protocol.DocumentHighlightKind.Read));
		Assert.AreEqual(DocumentHighlightKind.Write, DocumentHighlightKindConversion.FromProtocol(Protocol.DocumentHighlightKind.Write));
	}

	[TestMethod]
	public void FromProtocol_AnOmittedOrUnnumberedKind_ReadsAsText()
	{
		Assert.AreEqual(DocumentHighlightKind.Text, DocumentHighlightKindConversion.FromProtocol(null));
		Assert.AreEqual(DocumentHighlightKind.Text, DocumentHighlightKindConversion.FromProtocol((Protocol.DocumentHighlightKind)0));
		Assert.AreEqual(DocumentHighlightKind.Text, DocumentHighlightKindConversion.FromProtocol((Protocol.DocumentHighlightKind)4));
	}
}
