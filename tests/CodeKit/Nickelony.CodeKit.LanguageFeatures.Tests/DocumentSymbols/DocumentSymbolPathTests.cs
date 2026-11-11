using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentSymbolPathTests
{
	private static DocumentSymbol Symbol(string name, int start, int end, params DocumentSymbol[] children) =>
		new(name, DocumentSymbolKind.Function, TextRange.FromBounds(start, end)) { Children = children };

	[TestMethod]
	public void Find_NestedSymbols_ReturnsTheChainFromTheOutermostToTheInnermost()
	{
		DocumentSymbol inner = Symbol("inner", 30, 40);
		DocumentSymbol outer = Symbol("outer", 20, 50, inner);
		DocumentSymbol first = Symbol("first", 0, 10);

		IReadOnlyList<DocumentSymbolPathSegment> path = DocumentSymbolPath.Find([first, outer], offset: 35);

		Assert.HasCount(2, path);
		Assert.AreSame(outer, path[0].Symbol);
		Assert.AreSame(inner, path[1].Symbol);
	}

	[TestMethod]
	public void Find_EachSegment_OffersTheSymbolsOfItsLevel()
	{
		DocumentSymbol inner = Symbol("inner", 30, 40);
		DocumentSymbol otherInner = Symbol("other", 41, 45);
		DocumentSymbol outer = Symbol("outer", 20, 50, inner, otherInner);
		DocumentSymbol first = Symbol("first", 0, 10);

		DocumentSymbol[] roots = [first, outer];

		IReadOnlyList<DocumentSymbolPathSegment> path = DocumentSymbolPath.Find(roots, offset: 35);

		CollectionAssert.AreEqual(roots, path[0].Siblings.ToArray());
		CollectionAssert.AreEqual(new[] { inner, otherInner }, path[1].Siblings.ToArray());
	}

	[TestMethod]
	public void Find_OffsetOutsideEverySymbol_ReturnsAnEmptyPath() =>
		Assert.IsEmpty(DocumentSymbolPath.Find([Symbol("a", 10, 20)], offset: 25));

	[TestMethod]
	public void Find_OffsetInAParentOnly_StopsAtTheParent()
	{
		DocumentSymbol parent = Symbol("parent", 0, 50, Symbol("child", 10, 20));

		DocumentSymbolPathSegment segment = Assert.ContainsSingle(DocumentSymbolPath.Find([parent], offset: 30));

		Assert.AreSame(parent, segment.Symbol);
	}

	[TestMethod]
	[DataRow(10, true, DisplayName = "TheStartIsInside")]
	[DataRow(20, true, DisplayName = "TheEndIsInside")]
	[DataRow(9, false, DisplayName = "BeforeTheStartIsOutside")]
	[DataRow(21, false, DisplayName = "BehindTheEndIsOutside")]
	public void Find_RangeBounds_IncludeBothEnds(int offset, bool isInside) =>
		Assert.AreEqual(isInside, DocumentSymbolPath.Find([Symbol("a", 10, 20)], offset).Count == 1);

	[TestMethod]
	public void Find_SymbolsTouchingAtTheOffset_PrefersTheOneThatContainsItBeforeItsEnd()
	{
		DocumentSymbol ending = Symbol("ending", 0, 10);
		DocumentSymbol starting = Symbol("starting", 10, 20);

		DocumentSymbolPathSegment segment = Assert.ContainsSingle(DocumentSymbolPath.Find([ending, starting], offset: 10));

		Assert.AreSame(starting, segment.Symbol);
	}

	[TestMethod]
	public void Find_OverlappingSiblings_PrefersTheShorterOne()
	{
		DocumentSymbol wide = Symbol("wide", 0, 100);
		DocumentSymbol narrow = Symbol("narrow", 40, 60);

		Assert.AreSame(narrow, Assert.ContainsSingle(DocumentSymbolPath.Find([wide, narrow], offset: 50)).Symbol);
	}

	[TestMethod]
	public void Find_SymbolWithoutARange_ContainsNothingAndHidesItsChildren()
	{
		var rangeless = new DocumentSymbol("rangeless", DocumentSymbolKind.Namespace) { Children = [Symbol("child", 0, 10)] };
		Assert.IsEmpty(DocumentSymbolPath.Find([rangeless], offset: 5));
	}

	[TestMethod]
	public void Find_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolPath.Find(null!, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DocumentSymbolPath.Find([], -1));
	}
}
