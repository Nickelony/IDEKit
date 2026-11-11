using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Covers the payloads of the semantic-token delta and range requests.</summary>
[TestClass]
public sealed class SemanticTokensDeltaPayloadTests
{
	[TestMethod]
	public void SemanticTokensDeltaResponse_ReadsTheEditsOfADelta()
	{
		SemanticTokensDeltaResponse response = WireJsonTestHelpers.Deserialize<SemanticTokensDeltaResponse>(
			"""{ "resultId": "r2", "edits": [ { "start": 5, "deleteCount": 2, "data": [1, 2, 3] }, { "start": 9, "deleteCount": 1 } ] }"""
		);

		Assert.AreEqual("r2", response.ResultId);
		Assert.IsNull(response.Data);
		Assert.AreEqual(new SemanticTokensEditPayload(5, 2, [1, 2, 3]).Start, response.Edits![0].Start);
		Assert.AreSequenceEqual([1, 2, 3], response.Edits[0].Data!);
		Assert.IsNull(response.Edits[1].Data);
	}

	[TestMethod]
	public void SemanticTokensDeltaResponse_ReadsANewTokenSetInPlaceOfEdits()
	{
		SemanticTokensDeltaResponse response = WireJsonTestHelpers.Deserialize<SemanticTokensDeltaResponse>("""{ "resultId": "r3", "data": [0, 0, 5, 0, 0] }""");

		Assert.AreEqual("r3", response.ResultId);
		Assert.AreSequenceEqual([0, 0, 5, 0, 0], response.Data!);
		Assert.IsNull(response.Edits);
	}

	[TestMethod]
	public void SemanticTokensResponse_ReadsTheResultIdAndWritesNoneWhenAbsent()
	{
		SemanticTokensResponse withId = WireJsonTestHelpers.Deserialize<SemanticTokensResponse>("""{ "resultId": "r1", "data": [1] }""");
		string withoutId = JsonSerializer.Serialize(new SemanticTokensResponse([1]), LspSerialization.ForPayloads());

		Assert.AreEqual("r1", withId.ResultId);
		Assert.AreEqual("""{"data":[1]}""", withoutId);
	}

	[TestMethod]
	public void SemanticTokensProviderCapability_ReadsTheDeltaFlagAndTheRangeRequest()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>(
			"""{ "semanticTokensProvider": { "legend": { "tokenTypes": [], "tokenModifiers": [] }, "full": { "delta": true }, "range": true } }"""
		);

		SemanticTokensProviderCapability provider = capabilities.SemanticTokensProvider!.Value;

		Assert.IsTrue(provider.Full!.Value.IsSupported);
		Assert.IsTrue(provider.Full.Value.Delta);
		Assert.IsTrue(provider.Range!.Value.IsSupported);
	}

	[TestMethod]
	public void SemanticTokensFullPayload_AsABoolean_HasNoDelta()
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "semanticTokensProvider": { "full": true } }""");

		Assert.IsFalse(capabilities.SemanticTokensProvider!.Value.Full!.Value.Delta);
		Assert.IsNull(capabilities.SemanticTokensProvider.Value.Range);
	}

	[TestMethod]
	public void RequestParams_WriteTheDocumentAndTheirOwnMembers()
	{
		var document = new TextDocumentIdentifier("file:///a.lua");

		string delta = JsonSerializer.Serialize(new SemanticTokensDeltaParams(document, "r1"), LspSerialization.ForPayloads());

		string range = JsonSerializer.Serialize(
			new SemanticTokensRangeParams(document, new RangePayload(new PositionPayload(1, 0), new PositionPayload(4, 0))),
			LspSerialization.ForPayloads()
		);

		Assert.AreEqual("""{"textDocument":{"uri":"file:///a.lua"},"previousResultId":"r1"}""", delta);
		Assert.AreEqual("""{"textDocument":{"uri":"file:///a.lua"},"range":{"start":{"line":1,"character":0},"end":{"line":4,"character":0}}}""", range);
	}
}
