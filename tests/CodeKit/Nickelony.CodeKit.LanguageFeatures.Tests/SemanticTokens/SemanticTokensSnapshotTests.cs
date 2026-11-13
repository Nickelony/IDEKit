using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class SemanticTokensSnapshotTests
{
	[TestMethod]
	public void Constructor_KeepsTheTokensAndTheVersion()
	{
		var token = new SemanticToken(new TextRange(0, 5), "function");
		var set = new SemanticTokensSnapshot([token], version: 3);

		Assert.AreSame(token, Assert.ContainsSingle(set.Tokens));
		Assert.AreEqual(3L, set.Version);
	}

	[TestMethod]
	public void Constructor_WithoutAVersion_StatesNone() => Assert.IsNull(new SemanticTokensSnapshot([], version: null).Version);

	[TestMethod]
	public void Constructor_NullTokens_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new SemanticTokensSnapshot(null!, version: 1));

	[TestMethod]
	public void Constructor_NegativeVersion_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SemanticTokensSnapshot([], version: -1));

	[TestMethod]
	public void Empty_HoldsNoTokensAndNoVersion()
	{
		Assert.IsEmpty(SemanticTokensSnapshot.Empty.Tokens);
		Assert.IsNull(SemanticTokensSnapshot.Empty.Version);
	}
}
