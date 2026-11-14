using Nickelony.CodeKit.LanguageFeatures.Formatting;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FormattingOptionsTests
{
	[TestMethod]
	[DataRow(1, DisplayName = "Smallest positive width is preserved")]
	[DataRow(8, DisplayName = "Positive width is preserved")]
	public void TabSize_Positive_IsPreserved(int tabSize)
	{
		var options = new FormattingOptions { TabSize = tabSize, InsertSpaces = true };

		Assert.AreEqual(tabSize, options.TabSize);
		Assert.IsTrue(options.InsertSpaces);
	}

	[TestMethod]
	[DataRow(0, DisplayName = "Zero width uses DefaultTabSize")]
	[DataRow(-6, DisplayName = "Negative width uses DefaultTabSize")]
	[DataRow(int.MinValue, DisplayName = "Int32.MinValue uses DefaultTabSize")]
	public void TabSize_NonPositive_UsesDefaultTabSize(int tabSize)
	{
		var options = new FormattingOptions { TabSize = tabSize, InsertSpaces = false };

		Assert.AreEqual(FormattingOptions.DefaultTabSize, options.TabSize);
		Assert.IsFalse(options.InsertSpaces);
	}

	[TestMethod]
	public void Default_IndentsWithSpacesAtTheDefaultTabSize()
	{
		Assert.AreEqual(FormattingOptions.DefaultTabSize, FormattingOptions.Default.TabSize);
		Assert.IsTrue(FormattingOptions.Default.InsertSpaces);
		Assert.AreEqual(FormattingOptions.Default, new FormattingOptions());
	}

	[TestMethod]
	public void Default_LeavesTheWhitespaceOptionsToTheProvider()
	{
		Assert.IsNull(FormattingOptions.Default.TrimTrailingWhitespace);
		Assert.IsNull(FormattingOptions.Default.InsertFinalNewline);
		Assert.IsNull(FormattingOptions.Default.TrimFinalNewlines);
	}

	[TestMethod]
	public void WhitespaceOptions_ArePartOfTheValueEquality()
	{
		var trimming = new FormattingOptions { TrimTrailingWhitespace = true };

		Assert.AreNotEqual(FormattingOptions.Default, trimming);
		Assert.AreEqual(trimming, FormattingOptions.Default with { TrimTrailingWhitespace = true });
	}
}
