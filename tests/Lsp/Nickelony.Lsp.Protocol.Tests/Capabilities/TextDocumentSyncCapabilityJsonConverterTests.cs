namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class TextDocumentSyncCapabilityJsonConverterTests
{
	[TestMethod]
	[DataRow("0", TextDocumentSyncKind.None, DisplayName = "The number 0")]
	[DataRow("1", TextDocumentSyncKind.Full, DisplayName = "The number 1")]
	[DataRow("2", TextDocumentSyncKind.Incremental, DisplayName = "The number 2")]
	[DataRow("3", TextDocumentSyncKind.None, DisplayName = "A number past the known kinds")]
	[DataRow("-1", TextDocumentSyncKind.None, DisplayName = "A negative number")]
	[DataRow("1.5", TextDocumentSyncKind.None, DisplayName = "A number that is not an integer")]
	[DataRow("""{ "change": 1 }""", TextDocumentSyncKind.Full, DisplayName = "An options object with full sync")]
	[DataRow("""{ "change": 2, "openClose": true }""", TextDocumentSyncKind.Incremental, DisplayName = "An options object with incremental sync")]
	[DataRow("""{ "change": 7 }""", TextDocumentSyncKind.None, DisplayName = "An options object with an unknown kind")]
	[DataRow("""{ "change": "invalid" }""", TextDocumentSyncKind.None, DisplayName = "An options object with a non-numeric change")]
	[DataRow("{}", TextDocumentSyncKind.None, DisplayName = "An options object without a change member")]
	[DataRow("null", TextDocumentSyncKind.None, DisplayName = "A JSON null")]
	[DataRow("true", TextDocumentSyncKind.None, DisplayName = "A boolean")]
	[DataRow("\"full\"", TextDocumentSyncKind.None, DisplayName = "A string")]
	[DataRow("[1]", TextDocumentSyncKind.None, DisplayName = "An array")]
	public void Read_MapsTheAdvertisedShapeToASyncKind(string json, TextDocumentSyncKind expectedKind) =>
		Assert.AreEqual(expectedKind, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).Kind);

	[TestMethod]
	[DataRow(TextDocumentSyncKind.None, "0")]
	[DataRow(TextDocumentSyncKind.Full, "1")]
	[DataRow(TextDocumentSyncKind.Incremental, "2")]
	public void Write_NormalizesTheCapabilityToTheSyncKindNumber(TextDocumentSyncKind kind, string expectedJson) =>
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(new TextDocumentSyncCapability(kind)));

	[TestMethod]
	[DataRow("2", DisplayName = "The number form")]
	[DataRow("""{ "change": 2 }""", DisplayName = "An options object without a save member")]
	[DataRow("""{ "change": 2, "save": false }""", DisplayName = "A save member of false")]
	[DataRow("""{ "change": 2, "save": null }""", DisplayName = "A save member of null")]
	[DataRow("""{ "change": 2, "save": 1 }""", DisplayName = "A save member that is a number")]
	[DataRow("""{ "change": 2, "save": "yes" }""", DisplayName = "A save member that is a string")]
	[DataRow("""{ "change": 2, "save": [true] }""", DisplayName = "A save member that is an array")]
	public void Read_WithoutASaveRequest_LeavesSaveNull(string json) =>
		Assert.IsNull(WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).Save);

	[TestMethod]
	[DataRow("""{ "change": 2, "save": true }""", false, DisplayName = "A save member of true")]
	[DataRow("""{ "change": 2, "save": {} }""", false, DisplayName = "An options object without includeText")]
	[DataRow("""{ "change": 2, "save": { "includeText": false } }""", false, DisplayName = "An options object that leaves the text out")]
	[DataRow("""{ "change": 2, "save": { "includeText": true } }""", true, DisplayName = "An options object that asks for the text")]
	[DataRow("""{ "change": 2, "save": { "includeText": "true" } }""", false, DisplayName = "An includeText member that is not a boolean")]
	public void Read_WithASaveRequest_ReadsTheIncludeTextOption(string json, bool expectedIncludeText)
	{
		SaveOptionsPayload? save = WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).Save;

		Assert.IsNotNull(save);
		Assert.AreEqual(expectedIncludeText, save.Value.IncludeText);
	}

	[TestMethod]
	public void Read_ASaveRequestWithoutAChangeKind_KeepsTheSaveRequest()
	{
		TextDocumentSyncCapability capability = WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(
			"""{ "openClose": true, "save": { "includeText": true } }"""
		);

		Assert.AreEqual(TextDocumentSyncKind.None, capability.Kind);
		Assert.IsTrue(capability.Save?.IncludeText);
	}

	[TestMethod]
	[DataRow(false, """{"change":2,"save":{"includeText":false}}""")]
	[DataRow(true, """{"change":2,"save":{"includeText":true}}""")]
	public void Write_ACapabilityThatAsksForSaves_WritesTheObjectForm(bool includeText, string expectedJson) =>
		Assert.AreEqual(
			expectedJson,
			WireJsonTestHelpers.Serialize(
				new TextDocumentSyncCapability(TextDocumentSyncKind.Incremental) { Save = new SaveOptionsPayload { IncludeText = includeText } }
			)
		);

	[TestMethod]
	public void Write_ThenRead_RoundTripsTheSaveRequest()
	{
		var capability = new TextDocumentSyncCapability(TextDocumentSyncKind.Full) { Save = new SaveOptionsPayload { IncludeText = true } };

		Assert.AreEqual(capability, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(WireJsonTestHelpers.Serialize(capability)));
	}

	[TestMethod]
	public void Read_LeavesTheReaderAfterTheValue_SoLaterMembersStillBind()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "textDocumentSync": [1, 2], "hoverProvider": true }"""
		);

		Assert.AreEqual(TextDocumentSyncKind.None, capabilities.TextDocumentSync?.Kind);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
