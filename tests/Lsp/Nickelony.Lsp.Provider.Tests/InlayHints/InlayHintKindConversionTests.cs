using Nickelony.CodeKit.LanguageFeatures.InlayHints;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class InlayHintKindConversionTests
{
	[TestMethod]
	public void FromProtocol_MapsEachNumberedKindToTheMemberOfTheSameName()
	{
		Assert.AreEqual(InlayHintKind.Type, InlayHintKindConversion.FromProtocol(Protocol.InlayHintKind.Type));
		Assert.AreEqual(InlayHintKind.Parameter, InlayHintKindConversion.FromProtocol(Protocol.InlayHintKind.Parameter));
	}

	[TestMethod]
	public void FromProtocol_AnOmittedOrUnnumberedKind_ReadsAsOther()
	{
		Assert.AreEqual(InlayHintKind.Other, InlayHintKindConversion.FromProtocol(null));
		Assert.AreEqual(InlayHintKind.Other, InlayHintKindConversion.FromProtocol((Protocol.InlayHintKind)0));
		Assert.AreEqual(InlayHintKind.Other, InlayHintKindConversion.FromProtocol((Protocol.InlayHintKind)3));
	}
}
