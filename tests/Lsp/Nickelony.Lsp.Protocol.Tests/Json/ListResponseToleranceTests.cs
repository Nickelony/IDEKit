using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Covers the list responses that skip a <see langword="null"/> entry and an entry with a member of the wrong type
/// instead of failing the whole answer.
/// </summary>
[TestClass]
public sealed class ListResponseToleranceTests
{
	private const string Range = """{ "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }""";
	private const string Position = """{ "line": 0, "character": 1 }""";

	private const string Item =
		"""{ "name": "run", "kind": 12, "uri": "file:///workspace/a.lua", "range": """ + Range + """, "selectionRange": """ + Range + " }";

	private static JsonSerializerOptions CreateOptions(ILogger? logger = null) =>
		LspSerialization.ForMessages(logger ?? new RecordingLogger(LogLevel.Warning));

	private static T[] Read<T>(string json, ILogger? logger = null) => JsonSerializer.Deserialize<T[]>(json, CreateOptions(logger))!;

	[TestMethod]
	public void InlayHints_AnEntryWithAMalformedPosition_IsSkippedAndTheOthersStay()
	{
		InlayHintPayload[] hints = Read<InlayHintPayload>(
			"""[ { "position": """ + Position + """, "label": "a:" }, { "position": { "line": 1, "character": "x" }, "label": "b:" }, null ]"""
		);

		Assert.AreEqual(new PositionPayload(0, 1), Assert.ContainsSingle(hints).Position);
	}

	[TestMethod]
	public void DocumentHighlights_AnEntryWithAMalformedRange_IsSkippedAndTheOthersStay()
	{
		DocumentHighlightPayload[] highlights = Read<DocumentHighlightPayload>("""[ { "range": """ + Range + """ }, { "range": 5 }, null ]""");
		Assert.IsNotNull(Assert.ContainsSingle(highlights).Range);
	}

	[TestMethod]
	public void CodeLenses_AnEntryWithAMalformedRange_IsSkippedAndTheOthersStay()
	{
		CodeLensPayload[] lenses = Read<CodeLensPayload>("""[ { "range": """ + Range + """ }, { "range": 5 }, null ]""");
		Assert.IsNotNull(Assert.ContainsSingle(lenses).Range);
	}

	[TestMethod]
	public void DocumentLinks_AnEntryWithAMalformedRange_IsSkippedAndTheOthersStay()
	{
		DocumentLinkPayload[] links = Read<DocumentLinkPayload>(
			"""[ { "range": """ + Range + """, "target": "file:///a" }, { "range": 5 }, null ]"""
		);

		Assert.AreEqual("file:///a", Assert.ContainsSingle(links).Target);
	}

	[TestMethod]
	public void InlineValues_AnEntryWithAMalformedRange_IsSkippedAndTheOthersStay()
	{
		InlineValuePayload[] values = Read<InlineValuePayload>("""[ { "range": """ + Range + """, "text": "t" }, { "range": 5 }, null ]""");
		Assert.AreEqual("t", Assert.ContainsSingle(values).Text);
	}

	[TestMethod]
	public void HierarchyItems_AnEntryWithAMalformedName_IsSkippedAndTheOthersStay()
	{
		HierarchyItemPayload[] items = Read<HierarchyItemPayload>("[" + Item + """, { "name": 5 }, null ]""");
		Assert.AreEqual("run", Assert.ContainsSingle(items).Name);
	}

	[TestMethod]
	public void IncomingCalls_AnEntryWithAMalformedCaller_IsSkippedAndTheOthersStay()
	{
		CallHierarchyIncomingCallPayload[] calls = Read<CallHierarchyIncomingCallPayload>(
			"""[ { "from": """ + Item + """, "fromRanges": [ """ + Range + """ ] }, { "from": 5 }, null ]"""
		);

		Assert.AreEqual("run", Assert.ContainsSingle(calls).From?.Name);
	}

	[TestMethod]
	public void OutgoingCalls_AnEntryWithAMalformedCallee_IsSkippedAndTheOthersStay()
	{
		CallHierarchyOutgoingCallPayload[] calls = Read<CallHierarchyOutgoingCallPayload>(
			"""[ { "to": """ + Item + """, "fromRanges": [ """ + Range + """ ] }, { "to": 5 }, null ]"""
		);

		Assert.AreEqual("run", Assert.ContainsSingle(calls).To?.Name);
	}

	[TestMethod]
	public void ColorInformation_AnEntryWithAMalformedRange_IsSkippedAndTheOthersStay()
	{
		ColorInformationPayload[] colors = Read<ColorInformationPayload>(
			"""[ { "range": """ + Range + """, "color": { "red": 1, "green": 0, "blue": 0, "alpha": 1 } }, { "range": 5 }, null ]"""
		);

		Assert.AreEqual(1d, Assert.ContainsSingle(colors).Color?.Red);
	}

	[TestMethod]
	public void ColorPresentations_AnEntryWithAMalformedLabel_IsSkippedAndTheOthersStay()
	{
		ColorPresentationPayload[] presentations = Read<ColorPresentationPayload>("""[ { "label": "red" }, { "label": 5 }, null ]""");
		Assert.AreEqual("red", Assert.ContainsSingle(presentations).Label);
	}

	[TestMethod]
	public void SelectionRanges_AMalformedEntry_KeepsItsPositionAsAnEmptyChain()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		SelectionRangePayload[] chains = Read<SelectionRangePayload>(
			"""[ { "range": """ + Range + """ }, { "range": 5 }, null, { "range": """ + Range + """, "parent": { "range": """ + Range + " } } ]",
			logger
		);

		Assert.HasCount(4, chains);
		Assert.IsNotNull(chains[0].Range);
		Assert.IsNull(chains[1].Range);
		Assert.IsNull(chains[2].Range);
		Assert.IsNotNull(chains[3].Parent?.Range);
		Assert.HasCount(2, logger.Logs);
	}

	[TestMethod]
	public void SelectionRanges_ARootThatIsNoArray_ReadsAsAnEmptyArrayWithAWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		SelectionRangePayload[] chains = Read<SelectionRangePayload>("""{ "range": """ + Range + " }", logger);

		Assert.IsEmpty(chains);
		Assert.Contains(log => log.Contains("not an array", StringComparison.Ordinal), logger.Logs);
	}

	[TestMethod]
	public void SelectionRanges_ANullAnswer_ReadsAsNull() =>
		Assert.IsNull(JsonSerializer.Deserialize<SelectionRangePayload[]?>("null", CreateOptions()));
}
