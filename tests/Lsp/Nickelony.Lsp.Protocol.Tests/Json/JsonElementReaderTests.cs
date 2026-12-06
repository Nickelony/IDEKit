using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Pins the tolerant lookup contract of <see cref="JsonElementReader.TryGetProperty"/>: an exact name match wins
/// over a differently-cased sibling, a differently-cased name resolves through the fallback, and an absent property
/// reports failure with a default value.
/// </summary>
[TestClass]
public sealed class JsonElementReaderTests
{
	[TestMethod]
	public void TryGetProperty_ExactNameMatch_WinsOverACaseInsensitiveSibling()
	{
		using var document = JsonDocument.Parse("""{ "name": "exact", "NAME": "upper" }""");

		Assert.IsTrue(JsonElementReader.TryGetProperty(document.RootElement, "name", out JsonElement value));
		Assert.AreEqual("exact", value.GetString());
	}

	[TestMethod]
	public void TryGetProperty_DifferentCasing_ResolvesThroughTheFallback()
	{
		using var document = JsonDocument.Parse("""{ "Name": "value" }""");

		Assert.IsTrue(JsonElementReader.TryGetProperty(document.RootElement, "name", out JsonElement value));
		Assert.AreEqual("value", value.GetString());
	}

	[TestMethod]
	public void TryGetProperty_AbsentProperty_ReportsFailure()
	{
		using var document = JsonDocument.Parse("""{ "other": 1 }""");

		Assert.IsFalse(JsonElementReader.TryGetProperty(document.RootElement, "name", out JsonElement value));
		Assert.AreEqual(JsonValueKind.Undefined, value.ValueKind);
	}

	[TestMethod]
	public void TryGetProperty_NonObjectElement_ReportsFailureWithoutThrowing()
	{
		using var arrayDocument = JsonDocument.Parse("[1, 2, 3]");
		using var stringDocument = JsonDocument.Parse("\"text\"");

		// A non-object element has no properties; the Try* contract promises a false result instead of an
		// InvalidOperationException from JsonElement.TryGetProperty or EnumerateObject.
		Assert.IsFalse(JsonElementReader.TryGetProperty(arrayDocument.RootElement, "name", out JsonElement arrayValue));
		Assert.AreEqual(JsonValueKind.Undefined, arrayValue.ValueKind);
		Assert.IsFalse(JsonElementReader.TryGetProperty(stringDocument.RootElement, "name", out JsonElement stringValue));
		Assert.AreEqual(JsonValueKind.Undefined, stringValue.ValueKind);
	}

	[TestMethod]
	public void TryGetProperty_NullName_ThrowsForAnObjectAndForAnyOtherElement()
	{
		using var objectDocument = JsonDocument.Parse("""{ "name": 1 }""");
		using var arrayDocument = JsonDocument.Parse("[1]");

		Assert.ThrowsExactly<ArgumentNullException>(() => JsonElementReader.TryGetProperty(objectDocument.RootElement, null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => JsonElementReader.TryGetProperty(arrayDocument.RootElement, null!, out _));
	}

	[TestMethod]
	[DataRow("""{ "name": "text" }""", "text")]
	[DataRow("""{ "Name": "text" }""", "text")]
	[DataRow("""{ "name": 5 }""", null)]
	[DataRow("""{ "other": "text" }""", null)]
	[DataRow("""["text"]""", null)]
	public void GetString_ReadsOnlyAStringPropertyWithTheNameOrItsCaseInsensitiveMatch(string json, string? expected)
	{
		using var document = JsonDocument.Parse(json);
		Assert.AreEqual(expected, JsonElementReader.GetString(document.RootElement, "name"));
	}

	[TestMethod]
	public void GetString_NullName_Throws()
	{
		using var document = JsonDocument.Parse("{}");
		Assert.ThrowsExactly<ArgumentNullException>(() => JsonElementReader.GetString(document.RootElement, null!));
	}

	[TestMethod]
	[DataRow("""{ "flag": true }""", true)]
	[DataRow("""{ "Flag": false }""", false)]
	[DataRow("""{ "flag": "true" }""", null)]
	[DataRow("""{ "flag": 1 }""", null)]
	[DataRow("""{ "other": true }""", null)]
	[DataRow("""[true]""", null)]
	public void GetBoolean_ReadsOnlyABooleanPropertyWithTheNameOrItsCaseInsensitiveMatch(string json, bool? expected)
	{
		using var document = JsonDocument.Parse(json);
		Assert.AreEqual(expected, JsonElementReader.GetBoolean(document.RootElement, "flag"));
	}

	[TestMethod]
	public void GetBoolean_NullName_Throws()
	{
		using var document = JsonDocument.Parse("{}");
		Assert.ThrowsExactly<ArgumentNullException>(() => JsonElementReader.GetBoolean(document.RootElement, null!));
	}
}
