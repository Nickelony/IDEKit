using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FoldingRangeKindTests
{
	[TestMethod]
	public void WellKnownKinds_HaveUniqueIdentifiersAndAreRecognized()
	{
		// Derived from the public static surface so a newly added well-known kind cannot escape the check.
		FoldingRangeKind[] kinds = StaticMemberTestHelpers.GetPropertyValues<FoldingRangeKind>(typeof(FoldingRangeKind));

		Assert.AreSequenceEqual(["None", "Comment", "Imports", "Region"], [.. kinds.Select(kind => kind.Identifier)], SequenceOrder.InAnyOrder);

		// The protocol spells its kinds in lowercase, and each must resolve to the well-known instance instead of a phantom custom kind.
		foreach (FoldingRangeKind kind in kinds)
			Assert.AreSame(kind, FoldingRangeKind.FromIdentifier(kind.Identifier.ToLowerInvariant()));
	}

	[TestMethod]
	[DataRow("None")]
	[DataRow("comment")]
	[DataRow("REGION")]
	[DataRow(" Imports ")]
	public void CreateCustom_WellKnownIdentifiersRegardlessOfCasingOrPadding_ReturnTheWellKnownKind(string identifier) =>
		Assert.AreSame(FoldingRangeKind.FromIdentifier(identifier), FoldingRangeKind.CreateCustom(identifier));

	[TestMethod]
	public void CreateCustom_WellKnownName_IsTheWellKnownMemberItself()
	{
		Assert.AreSame(FoldingRangeKind.Imports, FoldingRangeKind.CreateCustom(" Imports "));
		Assert.AreSame(FoldingRangeKind.Region, FoldingRangeKind.CreateCustom("REGION"));
	}

	[TestMethod]
	public void CreateCustomAndFromIdentifier_BlankIdentifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => FoldingRangeKind.CreateCustom(" \t\r\n "));
		Assert.ThrowsExactly<ArgumentException>(() => FoldingRangeKind.FromIdentifier(" \t\r\n "));
		Assert.ThrowsExactly<ArgumentNullException>(() => FoldingRangeKind.CreateCustom(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => FoldingRangeKind.FromIdentifier(null!));
	}

	[TestMethod]
	public void CreateCustom_TrimsKeepsTheCasingAndComparesByIdentifier()
	{
		var created = FoldingRangeKind.CreateCustom("  host.Docs  ");
		var parsed = FoldingRangeKind.FromIdentifier("host.Docs");

		Assert.AreEqual("host.Docs", created.Identifier);
		Assert.AreEqual(created, parsed);
		Assert.AreEqual(created.GetHashCode(), parsed.GetHashCode());
		Assert.AreNotEqual(created, FoldingRangeKind.CreateCustom("host.docs"));
	}

	[TestMethod]
	public void ToStringAndOperators_UseTheIdentifier()
	{
		FoldingRangeKind kind = FoldingRangeKind.Region;

		Assert.AreEqual("Region", kind.ToString());
		Assert.IsTrue(kind == FoldingRangeKind.FromIdentifier("region"));
		Assert.IsTrue(kind != FoldingRangeKind.Comment);
		Assert.IsFalse(kind == FoldingRangeKind.Comment);
	}

	[TestMethod]
	public void EqualityOperators_NullOperands_CompareByIdentity()
	{
		FoldingRangeKind? missing = null;

		Assert.IsTrue(missing == null);
		Assert.IsFalse(missing != null);
		Assert.IsFalse(FoldingRangeKind.Region == null);
		Assert.IsTrue(FoldingRangeKind.Region != null);
		Assert.IsFalse(FoldingRangeKind.Region.Equals((FoldingRangeKind?)null));
	}
}
