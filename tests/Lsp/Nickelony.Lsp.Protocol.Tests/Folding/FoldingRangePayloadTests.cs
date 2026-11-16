using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Covers the folding-range payload and the tolerant reading of a <c>textDocument/foldingRange</c> response.
/// </summary>
[TestClass]
public sealed class FoldingRangePayloadTests
{
	[TestMethod]
	public void Deserialize_FullRange_ReadsEveryMember()
	{
		FoldingRangePayload range = WireJsonTestHelpers.Deserialize<FoldingRangePayload>(
			"""
			{
			  "startLine": 2,
			  "startCharacter": 9,
			  "endLine": 7,
			  "endCharacter": 3,
			  "kind": "imports",
			  "collapsedText": "imports..."
			}
			"""
		);

		Assert.AreEqual(2, range.StartLine);
		Assert.AreEqual(9, range.StartCharacter);
		Assert.AreEqual(7, range.EndLine);
		Assert.AreEqual(3, range.EndCharacter);
		Assert.AreEqual("imports", range.Kind);
		Assert.AreEqual("imports...", range.CollapsedText);
	}

	[TestMethod]
	public void Deserialize_RangeWithOnlyLines_LeavesTheOptionalMembersNull()
	{
		FoldingRangePayload range = WireJsonTestHelpers.Deserialize<FoldingRangePayload>("""{ "startLine": 0, "endLine": 3 }""");

		Assert.AreEqual(0, range.StartLine);
		Assert.AreEqual(3, range.EndLine);
		Assert.IsNull(range.StartCharacter);
		Assert.IsNull(range.EndCharacter);
		Assert.IsNull(range.Kind);
		Assert.IsNull(range.CollapsedText);
	}

	[TestMethod]
	public void Deserialize_AKindOutsideTheNamedSet_IsKeptAsTheServerSentIt()
	{
		FoldingRangePayload range = WireJsonTestHelpers.Deserialize<FoldingRangePayload>("""{ "startLine": 0, "endLine": 3, "kind": "docs" }""");
		Assert.AreEqual("docs", range.Kind);
	}

	[TestMethod]
	public void Serialize_WritesTheSpecMemberNames()
	{
		string json = WireJsonTestHelpers.Serialize(
			new FoldingRangePayload
			{
				StartLine = 1,
				StartCharacter = 2,
				EndLine = 3,
				EndCharacter = 4,
				Kind = "region",
				CollapsedText = "...",
			}
		);

		using var document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		Assert.AreEqual(1, root.GetProperty("startLine").GetInt32());
		Assert.AreEqual(2, root.GetProperty("startCharacter").GetInt32());
		Assert.AreEqual(3, root.GetProperty("endLine").GetInt32());
		Assert.AreEqual(4, root.GetProperty("endCharacter").GetInt32());
		Assert.AreEqual("region", root.GetProperty("kind").GetString());
		Assert.AreEqual("...", root.GetProperty("collapsedText").GetString());
	}

	[TestMethod]
	public void Deserialize_Collection_SkipsARangeWithoutBothLinesAndKeepsTheUsableOnes()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		FoldingRangePayload[]? ranges = JsonSerializer.Deserialize<FoldingRangePayload[]>(
			"""
			[
			  { "startLine": 0, "endLine": 2 },
			  { "startLine": 4 },
			  { "endLine": 9 },
			  null,
			  { "startLine": "x", "endLine": 9 },
			  { "startLine": 5, "endLine": 8, "kind": "comment" }
			]
			""",

			LspSerialization.ForMessages(logger)
		);

		Assert.IsNotNull(ranges);
		Assert.HasCount(2, ranges);
		Assert.AreEqual(2, ranges[0].EndLine);
		Assert.AreEqual("comment", ranges[1].Kind);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning));
	}

	[TestMethod]
	public void Deserialize_ANullResponse_IsNull()
	{
		FoldingRangePayload[]? ranges = JsonSerializer.Deserialize<FoldingRangePayload[]>(
			"null",
			LspSerialization.ForMessages(new RecordingLogger())
		);

		Assert.IsNull(ranges);
	}

	[TestMethod]
	public void Deserialize_AResponseThatIsNoArray_YieldsNoRanges()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		FoldingRangePayload[]? ranges = JsonSerializer.Deserialize<FoldingRangePayload[]>(
			"""{ "startLine": 0, "endLine": 2 }""",
			LspSerialization.ForMessages(logger)
		);

		Assert.IsNotNull(ranges);
		Assert.IsEmpty(ranges);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning));
	}
}
