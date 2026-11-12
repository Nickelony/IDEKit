using Nickelony.CodeKit.LanguageFeatures.Refresh;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerRefreshKindConversionTests
{
	[TestMethod]
	[DataRow(ServerRefreshKind.InlayHints, FeatureRefreshKinds.InlayHints)]
	[DataRow(ServerRefreshKind.CodeLenses, FeatureRefreshKinds.CodeLenses)]
	[DataRow(ServerRefreshKind.InlineValues, FeatureRefreshKinds.InlineValues)]
	public void ToFeatureRefreshKind_MapsEachFeatureToItsHostFeature(ServerRefreshKind kind, FeatureRefreshKinds expected) =>
		Assert.AreEqual(expected, ServerRefreshKindConversion.ToFeatureRefreshKind(kind));

	[TestMethod]
	public void ToFeatureRefreshKind_CoversEveryFeature()
	{
		foreach (ServerRefreshKind kind in Enum.GetValues<ServerRefreshKind>())
			Assert.AreNotEqual(FeatureRefreshKinds.None, ServerRefreshKindConversion.ToFeatureRefreshKind(kind), kind.ToString());
	}

	[TestMethod]
	public void ToFeatureRefreshKind_UndefinedFeature_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ServerRefreshKindConversion.ToFeatureRefreshKind((ServerRefreshKind)99));
}
