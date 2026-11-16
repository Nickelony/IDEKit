namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class CodeActionProviderCapabilityJsonConverterTests
{
	[TestMethod]
	[DataRow("true", true, null, DisplayName = "A boolean true")]
	[DataRow("false", false, null, DisplayName = "A boolean false")]
	[DataRow("{}", true, null, DisplayName = "An empty options object")]
	[DataRow("""{ "resolveProvider": true }""", true, true, DisplayName = "An options object that resolves")]
	[DataRow("""{ "resolveProvider": false }""", true, false, DisplayName = "An options object that declines to resolve")]
	[DataRow("""{ "resolveProvider": "yes" }""", true, null, DisplayName = "An options object with a non-boolean resolve flag")]
	[DataRow("""{ "codeActionKinds": ["quickfix"] }""", true, null, DisplayName = "An options object with other members")]
	[DataRow("null", false, null, DisplayName = "A JSON null")]
	[DataRow("5", false, null, DisplayName = "A number")]
	[DataRow("\"quickfix\"", false, null, DisplayName = "A string")]
	[DataRow("[true]", false, null, DisplayName = "An array")]
	public void Read_ReportsSupportAndTheResolveFlag(string json, bool expectedSupport, bool? expectedResolveProvider)
	{
		CodeActionProviderCapability capability = WireJsonTestHelpers.Deserialize<CodeActionProviderCapability>(json);

		Assert.AreEqual(expectedSupport, capability.IsSupported);
		Assert.AreEqual(expectedResolveProvider, capability.ResolveProvider);
	}

	[TestMethod]
	public void Read_ReportsTheCodeActionKindsInTheirOrder()
	{
		CodeActionProviderCapability capability = WireJsonTestHelpers.Deserialize<CodeActionProviderCapability>(
			"""{ "resolveProvider": true, "codeActionKinds": ["quickfix", "refactor.extract"] }"""
		);

		Assert.IsNotNull(capability.CodeActionKinds);
		Assert.AreSequenceEqual(["quickfix", "refactor.extract"], capability.CodeActionKinds);
	}

	[TestMethod]
	public void Read_SkipsAKindThatIsNotAString()
	{
		CodeActionProviderCapability capability = WireJsonTestHelpers.Deserialize<CodeActionProviderCapability>(
			"""{ "codeActionKinds": ["quickfix", 5, null, "source"] }"""
		);

		Assert.IsNotNull(capability.CodeActionKinds);
		Assert.AreSequenceEqual(["quickfix", "source"], capability.CodeActionKinds);
	}

	[TestMethod]
	[DataRow("true")]
	[DataRow("{}")]
	[DataRow("""{ "codeActionKinds": "quickfix" }""")]
	public void Read_WithoutAKindArray_ReportsNoKinds(string json) =>
		Assert.IsNull(WireJsonTestHelpers.Deserialize<CodeActionProviderCapability>(json).CodeActionKinds);

	[TestMethod]
	[DataRow(true, null, "true")]
	[DataRow(false, null, "false")]
	[DataRow(false, true, "false")]
	[DataRow(true, true, """{"resolveProvider":true}""")]
	public void Write_KeepsTheResolveFlagAndOtherwiseWritesABoolean(bool isSupported, bool? resolveProvider, string expectedJson) =>
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(new CodeActionProviderCapability(isSupported, resolveProvider)));

	[TestMethod]
	public void Write_KeepsTheKindsAndTheResolveFlag_SoReadingTheOutputGivesTheCapabilityBack()
	{
		var capability = new CodeActionProviderCapability(IsSupported: true, ResolveProvider: true) { CodeActionKinds = ["quickfix", "refactor"] };

		string json = WireJsonTestHelpers.Serialize(capability);

		Assert.AreEqual("""{"codeActionKinds":["quickfix","refactor"],"resolveProvider":true}""", json);

		CodeActionProviderCapability read = WireJsonTestHelpers.Deserialize<CodeActionProviderCapability>(json);

		Assert.AreEqual(true, read.ResolveProvider);
		Assert.AreSequenceEqual(["quickfix", "refactor"], read.CodeActionKinds ?? []);
	}

	[TestMethod]
	public void Read_LeavesTheReaderAfterTheValue_SoLaterMembersStillBind()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "codeActionProvider": { "resolveProvider": true, "codeActionKinds": ["refactor"] }, "hoverProvider": true }"""
		);

		Assert.AreEqual(true, capabilities.CodeActionProvider?.IsSupported);
		Assert.AreEqual(true, capabilities.CodeActionProvider?.ResolveProvider);
		Assert.AreSequenceEqual(["refactor"], capabilities.CodeActionProvider?.CodeActionKinds ?? []);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
