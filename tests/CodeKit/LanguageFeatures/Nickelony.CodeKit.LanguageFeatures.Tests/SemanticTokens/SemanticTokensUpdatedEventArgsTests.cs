using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class SemanticTokensUpdatedEventArgsTests
{
	[TestMethod]
	public void Constructor_NullElement_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new SemanticTokensUpdatedEventArgs(TestDocumentUris.Of("a.lua"), [null!], version: 1));

	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(
		Path.Combine(Path.GetTempPath(), "ls-language-features-semantic-tokens", "test.test")
	);

	[TestMethod]
	public void Constructor_CopiesTheSuppliedTokenList()
	{
		var originalToken = new SemanticToken(new TextRange(0, 6), "variable");
		var replacementToken = new SemanticToken(new TextRange(7, 6), "function");

		List<SemanticToken> sourceTokens = [originalToken];

		var eventArgs = new SemanticTokensUpdatedEventArgs(s_documentUri, sourceTokens, version: 1);

		sourceTokens[0] = replacementToken;
		sourceTokens.Add(replacementToken);

		// The payload is an owned snapshot: the source list cannot mutate what subscribers observe.
		Assert.HasCount(1, eventArgs.SemanticTokens);
		Assert.AreSame(originalToken, eventArgs.SemanticTokens[0]);
		Assert.ThrowsExactly<NotSupportedException>(() => ((IList<SemanticToken>)eventArgs.SemanticTokens)[0] = replacementToken);
	}

	[TestMethod]
	public void Constructor_EmptySourceList_StaysEmpty()
	{
		var sourceTokens = new List<SemanticToken>();
		var eventArgs = new SemanticTokensUpdatedEventArgs(s_documentUri, sourceTokens, version: 1);

		sourceTokens.Add(new SemanticToken(new TextRange(0, 6), "variable"));

		Assert.IsEmpty(eventArgs.SemanticTokens);
	}

	[TestMethod]
	public void Constructor_NegativeVersion_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SemanticTokensUpdatedEventArgs(s_documentUri, [], version: -1));

	[TestMethod]
	public void Version_IsTheVersionTheTokensWereComputedFor()
	{
		var eventArgs = new SemanticTokensUpdatedEventArgs(s_documentUri, [], version: 7);
		Assert.AreEqual(7L, eventArgs.Version);
	}

	[TestMethod]
	public void Version_OfATextWithoutANumber_IsNull()
	{
		var eventArgs = new SemanticTokensUpdatedEventArgs(s_documentUri, [], version: null);
		Assert.IsNull(eventArgs.Version);
	}

	[TestMethod]
	public void Version_Zero_IsTheNumberZeroAndNotTheAbsenceOfOne()
	{
		var eventArgs = new SemanticTokensUpdatedEventArgs(s_documentUri, [], version: 0);
		Assert.AreEqual(0L, eventArgs.Version);
	}
}
