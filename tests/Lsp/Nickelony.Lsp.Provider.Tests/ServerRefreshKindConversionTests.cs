using Nickelony.CodeKit.LanguageFeatures.Refresh;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerRefreshKindConversionTests
{
	[TestMethod]
	[DataRow(ServerRefreshKind.InlayHints, FeatureRefreshKind.InlayHints)]
	[DataRow(ServerRefreshKind.CodeLenses, FeatureRefreshKind.CodeLenses)]
	[DataRow(ServerRefreshKind.InlineValues, FeatureRefreshKind.InlineValues)]
	public void ToFeatureRefreshKind_MapsEachFeatureToItsHostFeature(ServerRefreshKind kind, FeatureRefreshKind expected) =>
		Assert.AreEqual(expected, ServerRefreshKindConversion.ToFeatureRefreshKind(kind));

	[TestMethod]
	public void ToFeatureRefreshKind_CoversEveryFeatureThatHasAHostFeature()
	{
		foreach (ServerRefreshKind kind in Enum.GetValues<ServerRefreshKind>().Where(static kind => kind < ServerRefreshKind.SemanticTokens))
			Assert.IsTrue(Enum.IsDefined(ServerRefreshKindConversion.ToFeatureRefreshKind(kind)), kind.ToString());
	}

	[TestMethod]
	[DataRow(ServerRefreshKind.SemanticTokens)]
	[DataRow(ServerRefreshKind.Diagnostics)]
	[DataRow((ServerRefreshKind)99)]
	public void ToFeatureRefreshKind_AFeatureWithoutAHostFeature_ThrowsArgumentOutOfRangeException(ServerRefreshKind kind) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ServerRefreshKindConversion.ToFeatureRefreshKind(kind));
}
