using Nickelony.CodeKit.LanguageFeatures.Folding;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class FoldingRangeTests
{
	[TestMethod]
	public void Constructor_StoresTheLines_AndLeavesTheKindAndTheCollapsedTextUnset()
	{
		var range = new FoldingRange(startLine: 2, endLine: 9);

		Assert.AreEqual(2, range.StartLine);
		Assert.AreEqual(9, range.EndLine);
		Assert.AreEqual(FoldingRangeKind.None, range.Kind);
		Assert.IsNull(range.CollapsedText);
	}

	[TestMethod]
	public void Constructor_ARangeOfOneLine_IsAccepted()
	{
		var range = new FoldingRange(startLine: 4, endLine: 4);
		Assert.AreEqual(range.StartLine, range.EndLine);
	}

	[TestMethod]
	public void Constructor_ANegativeStartLine_Throws() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FoldingRange(-1, 3));

	[TestMethod]
	public void Constructor_AnEndLineBeforeTheStartLine_Throws() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FoldingRange(5, 4));

	[TestMethod]
	public void Initializer_StoresTheKindAndTheCollapsedText()
	{
		var range = new FoldingRange(1, 6) { Kind = FoldingRangeKind.Comment, CollapsedText = "/* ... */" };

		Assert.AreEqual(FoldingRangeKind.Comment, range.Kind);
		Assert.AreEqual("/* ... */", range.CollapsedText);
	}

	[TestMethod]
	public void Initializer_ANullKind_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FoldingRange(1, 6) { Kind = null! });

	[TestMethod]
	public void Initializer_ACustomKind_IsKeptAndComparedByItsIdentifier()
	{
		var range = new FoldingRange(1, 6) { Kind = FoldingRangeKind.CreateCustom("docs") };

		Assert.AreEqual("docs", range.Kind.Identifier);
		Assert.AreEqual(range, new FoldingRange(1, 6) { Kind = FoldingRangeKind.FromIdentifier("docs") });
		Assert.AreNotEqual(range, new FoldingRange(1, 6));
	}

	[TestMethod]
	public void Equality_ComparesTheLinesTheKindAndTheCollapsedText()
	{
		var range = new FoldingRange(1, 6) { Kind = FoldingRangeKind.Region, CollapsedText = "..." };

		Assert.AreEqual(range, new FoldingRange(1, 6) { Kind = FoldingRangeKind.Region, CollapsedText = "..." });
		Assert.AreEqual(range.GetHashCode(), new FoldingRange(1, 6) { Kind = FoldingRangeKind.Region, CollapsedText = "..." }.GetHashCode());
		Assert.AreNotEqual(range, new FoldingRange(1, 7) { Kind = FoldingRangeKind.Region, CollapsedText = "..." });
		Assert.AreNotEqual(range, new FoldingRange(1, 6) { Kind = FoldingRangeKind.Imports, CollapsedText = "..." });
		Assert.AreNotEqual(range, new FoldingRange(1, 6) { Kind = FoldingRangeKind.Region });
	}
}
