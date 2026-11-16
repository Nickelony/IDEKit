using System.Text.Json;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers the willSave members of the text-document synchronization options and the payload that carries
/// the save reason.
/// </summary>
[TestClass]
public sealed class TextDocumentSyncWillSaveTests
{
	[TestMethod]
	public void TextDocumentSyncCapability_ReadsWillSaveAndWillSaveWaitUntil()
	{
		ServerCapabilities both = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "textDocumentSync": { "change": 2, "openClose": true, "willSave": true, "willSaveWaitUntil": true } }"""
		);

		ServerCapabilities onlyNotification = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "textDocumentSync": { "change": 1, "willSave": true } }"""
		);

		ServerCapabilities neither = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "textDocumentSync": { "change": 1, "willSave": "yes" } }"""
		);

		Assert.IsTrue(both.TextDocumentSync!.Value.WillSave);
		Assert.IsTrue(both.TextDocumentSync.Value.WillSaveWaitUntil);
		Assert.IsTrue(onlyNotification.TextDocumentSync!.Value.WillSave);
		Assert.IsFalse(onlyNotification.TextDocumentSync.Value.WillSaveWaitUntil);
		Assert.IsFalse(neither.TextDocumentSync!.Value.WillSave);
	}

	[TestMethod]
	public void TextDocumentSyncCapability_InTheNumberForm_AsksForNeitherWillSaveMember()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "textDocumentSync": 2 }""");

		Assert.IsFalse(capabilities.TextDocumentSync!.Value.WillSave);
		Assert.IsFalse(capabilities.TextDocumentSync.Value.WillSaveWaitUntil);
	}

	[TestMethod]
	public void TextDocumentSyncCapability_WithWillSave_WritesTheObjectFormThatKeepsIt()
	{
		var capability = new TextDocumentSyncCapability(TextDocumentSyncKind.Incremental)
		{
			OpenClose = true,
			Save = new SaveOptionsPayload(),
			WillSave = true,
			WillSaveWaitUntil = true,
		};

		string json = JsonSerializer.Serialize(capability, LspSerialization.ForPayloads());
		TextDocumentSyncCapability roundTripped = JsonSerializer.Deserialize<TextDocumentSyncCapability>(json, LspSerialization.ForPayloads());

		Assert.IsTrue(roundTripped.WillSave);
		Assert.IsTrue(roundTripped.WillSaveWaitUntil);
		Assert.AreEqual(TextDocumentSyncKind.Incremental, roundTripped.Kind);
	}

	[TestMethod]
	public void WillSaveTextDocumentParams_WritesTheReasonAsANumber()
	{
		string json = JsonSerializer.Serialize(
			new WillSaveTextDocumentParams(new TextDocumentIdentifier("file:///a.lua"), TextDocumentSaveReason.FocusOut),
			LspSerialization.ForPayloads()
		);

		Assert.AreEqual("""{"textDocument":{"uri":"file:///a.lua"},"reason":3}""", json);
	}
}
