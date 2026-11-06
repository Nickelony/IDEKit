using System.Reflection;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class FoldingRangeKindConversionTests
{
	[TestMethod]
	public void FromProtocol_NamedKind_ReturnsItsWellKnownKind()
	{
		Assert.AreSame(FoldingRangeKind.Comment, FoldingRangeKindConversion.FromProtocol("comment"));
		Assert.AreSame(FoldingRangeKind.Imports, FoldingRangeKindConversion.FromProtocol("imports"));
		Assert.AreSame(FoldingRangeKind.Region, FoldingRangeKindConversion.FromProtocol("region"));
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public void FromProtocol_NoKind_ReturnsNone(string? kind) => Assert.AreSame(FoldingRangeKind.None, FoldingRangeKindConversion.FromProtocol(kind));

	[TestMethod]
	public void FromProtocol_AKindTheProtocolDoesNotName_StaysACustomKind()
	{
		FoldingRangeKind kind = FoldingRangeKindConversion.FromProtocol("docs");

		Assert.AreEqual("docs", kind.Identifier);
		Assert.AreEqual(FoldingRangeKind.CreateCustom("docs"), kind);
		Assert.AreNotEqual(FoldingRangeKind.None, kind);
	}

	[TestMethod]
	public void FromProtocol_ANamedKindInAnotherCasing_ReturnsTheWellKnownKind() =>
		Assert.AreSame(FoldingRangeKind.Comment, FoldingRangeKindConversion.FromProtocol("Comment"));

	[TestMethod]
	public void TheKindsTheClientCapabilitiesAdvertise_AreEachMappedToAWellKnownKindOfItsOwn()
	{
		JsonElement advertised = JsonSerializer
			.SerializeToElement(LanguageServerClientCapabilitiesBuilder.Build(LanguageServerClientCapabilitiesOptions.Default))
			.GetProperty("textDocument")
			.GetProperty("foldingRange")
			.GetProperty("foldingRangeKind")
			.GetProperty("valueSet");

		string[] mapped = [.. advertised.EnumerateArray().Select(kind => FoldingRangeKindConversion.FromProtocol(kind.GetString()).Identifier)];

		// Every well-known kind but None names an advertised kind, and no two kinds share a member.
		string[] wellKnown =
		[
			.. typeof(FoldingRangeKind)
				.GetProperties(BindingFlags.Public | BindingFlags.Static)
				.Where(property => property.PropertyType == typeof(FoldingRangeKind))
				.Select(property => (FoldingRangeKind)property.GetValue(null)!)
				.Where(kind => kind != FoldingRangeKind.None)
				.Select(kind => kind.Identifier),
		];

		Assert.AreSequenceEqual(wellKnown, mapped, SequenceOrder.InAnyOrder);
	}
}
