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
		SemanticTokensDeltaResponse response = WireJsonTestHelpers.Deserialize<SemanticTokensDeltaResponse>(
			"""{ "resultId": "r3", "data": [0, 0, 5, 0, 0] }"""
		);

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
	[DataRow("""{ "resultId": "r1", "data": [0, "x"] }""", DisplayName = "A stream entry that is no integer")]
	[DataRow("""{ "resultId": "r1", "data": [0, null] }""", DisplayName = "A stream entry that is null")]
	[DataRow("""{ "resultId": "r1", "edits": [ null ] }""", DisplayName = "An edit that is null")]
	[DataRow("""{ "resultId": "r1", "edits": [ { "start": "x", "deleteCount": 1 } ] }""", DisplayName = "An edit with a start that is no integer")]
	public void SemanticTokensDeltaResponse_AMalformedEntry_FailsTheWholeAnswer(string json) =>
		Assert.ThrowsExactly<JsonException>(() => WireJsonTestHelpers.Deserialize<SemanticTokensDeltaResponse>(json));

	[TestMethod]
	[DataRow("""{ "resultId": "r1", "data": [0, "x"] }""", DisplayName = "A stream entry that is no integer")]
	[DataRow("""{ "resultId": "r1", "data": [0, null] }""", DisplayName = "A stream entry that is null")]
	public void SemanticTokensResponse_AMalformedEntry_FailsTheWholeAnswer(string json) =>
		Assert.ThrowsExactly<JsonException>(() => WireJsonTestHelpers.Deserialize<SemanticTokensResponse>(json));

	[TestMethod]
	public void Deserialize_AnAnswerWithoutAStreamOrAnId_LeavesThemNull()
	{
		SemanticTokensResponse full = WireJsonTestHelpers.Deserialize<SemanticTokensResponse>("""{ "resultId": "r1" }""");
		SemanticTokensDeltaResponse delta = WireJsonTestHelpers.Deserialize<SemanticTokensDeltaResponse>("""{ "edits": [] }""");

		Assert.IsNull(full.Data);
		Assert.IsNull(delta.ResultId);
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

		Assert.AreEqual(
			"""{"textDocument":{"uri":"file:///a.lua"},"range":{"start":{"line":1,"character":0},"end":{"line":4,"character":0}}}""",
			range
		);
	}
}
