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
	public void ToFeatureRefreshKind_CoversEveryFeatureThatHasAHostFeature()
	{
		foreach (ServerRefreshKind kind in Enum.GetValues<ServerRefreshKind>().Where(static kind => kind < ServerRefreshKind.SemanticTokens))
			Assert.AreNotEqual(FeatureRefreshKinds.None, ServerRefreshKindConversion.ToFeatureRefreshKind(kind), kind.ToString());
	}

	[TestMethod]
	[DataRow(ServerRefreshKind.SemanticTokens)]
	[DataRow(ServerRefreshKind.Diagnostics)]
	[DataRow((ServerRefreshKind)99)]
	public void ToFeatureRefreshKind_AFeatureWithoutAHostFeature_ThrowsArgumentOutOfRangeException(ServerRefreshKind kind) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ServerRefreshKindConversion.ToFeatureRefreshKind(kind));
}
