using System.Globalization;

namespace Nickelony.Lsp.Client.Tests;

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
	[DataRow("0")]
	[DataRow("1")]
	[DataRow("2")]
	public void Write_ACapabilityReadFromTheNumberForm_WritesTheNumberFormAgain(string numberJson) =>
		Assert.AreEqual(numberJson, WireJsonTestHelpers.Serialize(WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(numberJson)));

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Full, """{"change":1}""")]
	[DataRow(TextDocumentSyncKind.Incremental, """{"change":2}""")]
	public void Write_ABareCapabilityOfAKindThatSynchronizesDocuments_WritesTheObjectForm(TextDocumentSyncKind kind, string expectedJson)
	{
		// The number form of such a kind would also ask for the save, which a bare capability does not.
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(new TextDocumentSyncCapability(kind)));
	}

	[TestMethod]
	public void Write_ABareCapabilityOfKindNone_WritesTheNumberForm() =>
		Assert.AreEqual("0", WireJsonTestHelpers.Serialize(new TextDocumentSyncCapability(TextDocumentSyncKind.None)));

	[TestMethod]
	[DataRow("0", false, DisplayName = "The number 0 asks for no documents at all")]
	[DataRow("1", true, DisplayName = "The number 1")]
	[DataRow("2", true, DisplayName = "The number 2")]
	[DataRow("3", false, DisplayName = "A number past the known kinds")]
	[DataRow("-1", false, DisplayName = "A negative number")]
	[DataRow("1.5", false, DisplayName = "A number that is not an integer")]
	[DataRow("""{ "change": 2, "openClose": true }""", true, DisplayName = "An options object that asks for the open and close")]
	[DataRow("""{ "change": 2, "openClose": false }""", false, DisplayName = "An options object that declines the open and close")]
	[DataRow("""{ "change": 2 }""", false, DisplayName = "An options object that leaves the member out")]
	[DataRow("{}", false, DisplayName = "An options object without members")]
	[DataRow("""{ "change": 2, "openClose": null }""", false, DisplayName = "An openClose member of null")]
	[DataRow("""{ "change": 2, "openClose": 1 }""", false, DisplayName = "An openClose member that is a number")]
	[DataRow("""{ "change": 2, "openClose": "true" }""", false, DisplayName = "An openClose member that is a string")]
	[DataRow("true", false, DisplayName = "A boolean")]
	[DataRow("\"full\"", false, DisplayName = "A string")]
	[DataRow("[1]", false, DisplayName = "An array")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void Read_ReadsTheOpenAndCloseFlagFromTheAdvertisedShape(string json, bool? expectedOpenClose) =>
		Assert.AreEqual<bool?>(expectedOpenClose, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).OpenClose);

	[TestMethod]
	public void Read_CapabilitiesWithoutTextDocumentSync_LeaveTheCapabilityNull()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "hoverProvider": true }""");
		Assert.IsNull(capabilities.TextDocumentSync);
	}

	[TestMethod]
	[DataRow("0", DisplayName = "The number 0")]
	[DataRow("3", DisplayName = "A number past the known kinds")]
	[DataRow("""{ "change": 2 }""", DisplayName = "An options object without a save member")]
	[DataRow("""{ "change": 2, "save": false }""", DisplayName = "A save member of false")]
	[DataRow("""{ "change": 2, "save": null }""", DisplayName = "A save member of null")]
	[DataRow("""{ "change": 2, "save": 1 }""", DisplayName = "A save member that is a number")]
	[DataRow("""{ "change": 2, "save": "yes" }""", DisplayName = "A save member that is a string")]
	[DataRow("""{ "change": 2, "save": [true] }""", DisplayName = "A save member that is an array")]
	public void Read_WithoutASaveRequest_LeavesSaveNull(string json) =>
		Assert.IsNull(WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).Save);

	[TestMethod]
	[DataRow("1", DisplayName = "The number 1")]
	[DataRow("2", DisplayName = "The number 2")]
	public void Read_TheNumberFormOfAKindThatSynchronizesDocuments_AsksForTheSaveWithoutTheText(string json)
	{
		SaveOptionsPayload? save = WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).Save;

		Assert.IsNotNull(save);
		Assert.IsFalse(save.Value.IncludeText);
	}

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
	[DataRow(false, "2")]
	[DataRow(true, """{"change":2,"save":{"includeText":true}}""")]
	public void Write_ACapabilityThatAsksForSaves_WritesTheObjectFormOnlyForTheSaveThatCarriesTheText(bool includeText, string expectedJson)
	{
		Assert.AreEqual(
			expectedJson,

			WireJsonTestHelpers.Serialize(
				new TextDocumentSyncCapability(TextDocumentSyncKind.Incremental) { Save = new SaveOptionsPayload { IncludeText = includeText } }
			)
		);
	}

	[TestMethod]
	public void Write_ThenRead_RoundTripsTheSaveRequest()
	{
		var capability = new TextDocumentSyncCapability(TextDocumentSyncKind.Full)
		{
			OpenClose = true,
			Save = new SaveOptionsPayload { IncludeText = true },
		};

		Assert.AreEqual(capability, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(WireJsonTestHelpers.Serialize(capability)));
	}

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental, true, true, "2")]
	[DataRow(TextDocumentSyncKind.None, false, false, "0")]
	[DataRow(TextDocumentSyncKind.Incremental, true, false, """{"change":2,"openClose":true}""")]
	[DataRow(TextDocumentSyncKind.Incremental, false, true, """{"change":2,"openClose":false,"save":{"includeText":false}}""")]
	[DataRow(TextDocumentSyncKind.None, true, false, """{"change":0,"openClose":true}""")]
	public void Write_TheNumberForm_IsUsedOnlyWhenItSaysTheOpenAndCloseFlagAndTheSaveRequest(
		TextDocumentSyncKind kind,
		bool openClose,
		bool asksForSave,
		string expectedJson
	)
	{
		var capability = new TextDocumentSyncCapability(kind) { OpenClose = openClose, Save = asksForSave ? new SaveOptionsPayload() : null };
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(capability));
	}

	[TestMethod]
	[DataRow(true, """{"change":2,"openClose":true,"save":{"includeText":true}}""")]
	[DataRow(false, """{"change":2,"openClose":false,"save":{"includeText":true}}""")]
	public void Write_AnOpenAndCloseFlagWithASaveRequestThatCarriesTheText_WritesBothMembers(bool openClose, string expectedJson)
	{
		Assert.AreEqual(
			expectedJson,

			WireJsonTestHelpers.Serialize(
				new TextDocumentSyncCapability(TextDocumentSyncKind.Incremental)
				{
					OpenClose = openClose,
					Save = new SaveOptionsPayload { IncludeText = true },
				}
			)
		);
	}

	[TestMethod]
	[DataRow(TextDocumentSyncKind.Incremental, true)]
	[DataRow(TextDocumentSyncKind.Incremental, false)]
	[DataRow(TextDocumentSyncKind.Full, true)]
	[DataRow(TextDocumentSyncKind.None, false)]
	[DataRow(TextDocumentSyncKind.None, true)]
	public void Write_ThenRead_RoundTripsTheOpenAndCloseFlag(TextDocumentSyncKind kind, bool openClose)
	{
		var capability = new TextDocumentSyncCapability(kind) { OpenClose = openClose };
		Assert.AreEqual(capability, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(WireJsonTestHelpers.Serialize(capability)));
	}

	[TestMethod]
	public void Write_ASaveRequestThatLeavesTheOpenAndCloseFlagUnset_ReadsBackAsDeclined()
	{
		var capability = new TextDocumentSyncCapability(TextDocumentSyncKind.Incremental) { Save = new SaveOptionsPayload { IncludeText = true } };

		string json = WireJsonTestHelpers.Serialize(capability);

		Assert.AreEqual("""{"change":2,"save":{"includeText":true}}""", json);
		Assert.AreEqual<bool?>(false, WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>(json).OpenClose);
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

	[TestMethod]
	[DataRow("de-DE")]
	[DataRow("fa-IR")]
	[DataRow("ar-SA")]
	[DataRow("sv-SE")]
	[DataRow("tr-TR")]
	public void RoundTrip_UnderANonInvariantCulture_ProducesTheWireTextOfTheInvariantCulture(string cultureName)
	{
		CultureInfo originalCulture = CultureInfo.CurrentCulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

			string text =
				WireJsonTestHelpers.Serialize(WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>("2"))
				+ "|"
				+ WireJsonTestHelpers.Serialize(WireJsonTestHelpers.Deserialize<TextDocumentSyncCapability>("""{"openClose":true,"change":1}"""));

			Assert.AreEqual("""2|{"change":1,"openClose":true}""", text);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}
}
