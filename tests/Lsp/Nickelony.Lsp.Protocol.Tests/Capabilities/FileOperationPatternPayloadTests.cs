using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class FileOperationPatternPayloadTests
{
	[TestMethod]
	[DataRow("file", FileOperationPatternKind.File)]
	[DataRow("folder", FileOperationPatternKind.Folder)]
	public void Deserialize_AKindTheProtocolDefines_ReadsTheMember(string wire, FileOperationPatternKind expected)
	{
		FileOperationPatternPayload pattern = Read($$"""{ "glob": "**/*.lua", "matches": "{{wire}}" }""");

		Assert.AreEqual("**/*.lua", pattern.Glob);
		Assert.AreEqual(expected, pattern.Matches);
	}

	[TestMethod]
	[DataRow("""{ "glob": "**" }""")]
	[DataRow("""{ "glob": "**", "matches": null }""")]
	[DataRow("""{ "glob": "**", "matches": "directory" }""")]
	[DataRow("""{ "glob": "**", "matches": "File" }""")]
	[DataRow("""{ "glob": "**", "matches": "" }""")]
	public void Deserialize_AnAbsentNullOrUnknownKind_ReadsAsNullWithoutFailing(string json)
	{
		FileOperationPatternPayload pattern = Read(json);

		Assert.AreEqual("**", pattern.Glob);
		Assert.IsNull(pattern.Matches);
	}

	[TestMethod]
	[DataRow("""{ "glob": "**", "matches": 1 }""")]
	[DataRow("""{ "glob": "**", "matches": true }""")]
	[DataRow("""{ "glob": "**", "matches": { "kind": "file" } }""")]
	[DataRow("""{ "glob": "**", "matches": ["file"] }""")]
	public void Deserialize_AKindThatIsNotAString_FailsThePattern(string json) => Assert.ThrowsExactly<JsonException>(() => Read(json));

	[TestMethod]
	public void Serialize_WritesTheProtocolStrings()
	{
		Assert.AreEqual(
			"""{"glob":"**","matches":"file","options":null}""",
			JsonSerializer.Serialize(new FileOperationPatternPayload("**", FileOperationPatternKind.File, null))
		);

		Assert.AreEqual(
			"""{"glob":"**","matches":"folder","options":null}""",
			JsonSerializer.Serialize(new FileOperationPatternPayload("**", FileOperationPatternKind.Folder, null))
		);

		Assert.AreEqual(
			"""{"glob":"**","matches":null,"options":null}""",
			JsonSerializer.Serialize(new FileOperationPatternPayload("**", null, null))
		);
	}

	[TestMethod]
	public void Serialize_AnUndefinedKind_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			JsonSerializer.Serialize(new FileOperationPatternPayload("**", (FileOperationPatternKind)5, null))
		);

	private static FileOperationPatternPayload Read(string json) => WireJsonTestHelpers.Deserialize<FileOperationPatternPayload>(json);
}
