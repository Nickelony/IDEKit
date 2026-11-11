namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class InlayHintProviderCapabilityJsonConverterTests
{
	[TestMethod]
	[DataRow("true", true, null, DisplayName = "A boolean true")]
	[DataRow("false", false, null, DisplayName = "A boolean false")]
	[DataRow("{}", true, null, DisplayName = "An empty options object")]
	[DataRow("""{ "resolveProvider": true }""", true, true, DisplayName = "An options object that resolves")]
	[DataRow("""{ "resolveProvider": false, "documentSelector": null }""", true, false, DisplayName = "Registration options that decline to resolve")]
	[DataRow("null", false, null, DisplayName = "A JSON null")]
	public void Read_ReportsSupportAndTheResolveFlag(string json, bool expectedSupport, bool? expectedResolveProvider)
	{
		InlayHintProviderCapability capability = WireJsonTestHelpers.Deserialize<InlayHintProviderCapability>(json);

		Assert.AreEqual(expectedSupport, capability.IsSupported);
		Assert.AreEqual(expectedResolveProvider, capability.ResolveProvider);
	}

	[TestMethod]
	public void Read_LeavesTheReaderAfterTheValue_SoLaterMembersStillBind()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "inlayHintProvider": { "resolveProvider": true }, "hoverProvider": true }"""
		);

		Assert.AreEqual(new InlayHintProviderCapability(IsSupported: true, ResolveProvider: true), capabilities.InlayHintProvider);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
