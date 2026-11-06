using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class FoldingRangeKindConversionTests
{
	[TestMethod]
	[DataRow("comment", FoldingRangeKind.Comment)]
	[DataRow("imports", FoldingRangeKind.Imports)]
	[DataRow("region", FoldingRangeKind.Region)]
	public void FromProtocol_NamedKind_ReturnsItsMember(string kind, FoldingRangeKind expected) =>
		Assert.AreEqual(expected, FoldingRangeKindConversion.FromProtocol(kind));

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("docs")]
	[DataRow("Comment")]
	public void FromProtocol_NoKindOrAnotherKind_ReturnsNone(string? kind) =>
		Assert.AreEqual(FoldingRangeKind.None, FoldingRangeKindConversion.FromProtocol(kind));

	[TestMethod]
	public void TheKindsTheClientCapabilitiesAdvertise_AreEachMappedToAMemberOfItsOwn()
	{
		JsonElement advertised = JsonSerializer
			.SerializeToElement(LanguageServerClientCapabilitiesBuilder.Build(LanguageServerClientCapabilitiesOptions.Default))
			.GetProperty("textDocument")
			.GetProperty("foldingRange")
			.GetProperty("foldingRangeKind")
			.GetProperty("valueSet");

		FoldingRangeKind[] mapped = [.. advertised.EnumerateArray().Select(kind => FoldingRangeKindConversion.FromProtocol(kind.GetString()))];

		// Every member but None names an advertised kind, and no two kinds share a member.
		Assert.AreSequenceEqual([.. Enum.GetValues<FoldingRangeKind>().Where(member => member != FoldingRangeKind.None)], [.. mapped.Order()]);
	}
}
