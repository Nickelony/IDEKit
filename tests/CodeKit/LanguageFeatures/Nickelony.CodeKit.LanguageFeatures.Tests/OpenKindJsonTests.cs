using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>Pins the one JSON form of the open kinds: the identifier as a string.</summary>
[TestClass]
public sealed class OpenKindJsonTests
{
	private sealed record Holder(DocumentSymbolKind Symbol, CompletionItemKind Completion, FoldingRangeKind Folding);

	[TestMethod]
	public void Serialize_WritesTheIdentifierOfEachKindAsAString()
	{
		string json = JsonSerializer.Serialize(new Holder(DocumentSymbolKind.EnumMember, CompletionItemKind.Keyword, FoldingRangeKind.Region));
		Assert.AreEqual("""{"Symbol":"EnumMember","Completion":"Keyword","Folding":"Region"}""", json);
	}

	[TestMethod]
	public void Deserialize_ReadsAWellKnownIdentifierInAnyCasingAsTheWellKnownKind()
	{
		Holder? holder = JsonSerializer.Deserialize<Holder>("""{"Symbol":"function","Completion":"KEYWORD","Folding":"region"}""");

		Assert.IsNotNull(holder);
		Assert.AreSame(DocumentSymbolKind.Function, holder.Symbol);
		Assert.AreSame(CompletionItemKind.Keyword, holder.Completion);
		Assert.AreSame(FoldingRangeKind.Region, holder.Folding);
	}

	[TestMethod]
	public void RoundTrip_KeepsACustomKindWithItsExactCasing()
	{
		var written = new Holder(
			DocumentSymbolKind.CreateCustom("vendor.Chapter"),
			CompletionItemKind.CreateCustom("vendor.Snippet"),
			FoldingRangeKind.CreateCustom("vendor.Fold")
		);

		Holder? read = JsonSerializer.Deserialize<Holder>(JsonSerializer.Serialize(written));

		Assert.IsNotNull(read);
		Assert.AreEqual(written.Symbol, read.Symbol);
		Assert.AreEqual(written.Completion, read.Completion);
		Assert.AreEqual(written.Folding, read.Folding);
		Assert.AreEqual("vendor.Chapter", read.Symbol.Identifier);
	}

	[TestMethod]
	public void Serialize_ANullKind_WritesNull() => Assert.AreEqual("null", JsonSerializer.Serialize<DocumentSymbolKind?>(null));

	[TestMethod]
	[DataRow("\"\"")]
	[DataRow("\"   \"")]
	[DataRow("12")]
	[DataRow("true")]
	[DataRow("{}")]
	[DataRow("[]")]
	public void Deserialize_ABlankOrNonStringValue_Throws(string json)
	{
		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<DocumentSymbolKind>(json));
		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<CompletionItemKind>(json));
		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<FoldingRangeKind>(json));
	}
}
