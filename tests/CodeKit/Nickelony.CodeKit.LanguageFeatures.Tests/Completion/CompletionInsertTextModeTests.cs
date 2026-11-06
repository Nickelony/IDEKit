using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>Pins the LSP numeric contract of the insert-text mode vocabulary.</summary>
[TestClass]
public sealed class CompletionInsertTextModeTests
{
	[TestMethod]
	[DataRow(CompletionInsertTextMode.AsIs, 1)]
	[DataRow(CompletionInsertTextMode.AdjustIndentation, 2)]
	public void InsertTextMode_MatchesLspNumericContract(CompletionInsertTextMode mode, int expectedValue) =>
		Assert.AreEqual(expectedValue, (int)mode);
}
