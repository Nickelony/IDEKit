using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class StickyScrollPlannerTests
{
	// Lines: 0 "class A", 1 "  method m", 2 "    body1", 3 "    body2", 4 "  end", 5 "end", 6 "class B", 7 "end".
	private const string Text = "class A\n  method m\n    body1\n    body2\n  end\nend\nclass B\nend\n";

	private static DocumentSymbolSnapshot Snapshot()
	{
		DocumentSymbol m = Symbol("m", From("  method m"), End("  end"));

		DocumentSymbol a = new(
			name: "A",
			kind: DocumentSymbolKind.Class,
			range: TextRange.FromBounds(0, From("end\nclass B") + 3),
			selectionRange: TextRange.FromBounds(6, 7)
		)
		{
			Children = [m],
		};

		DocumentSymbol b = Symbol("B", From("class B"), Text.Length - 1);

		return new DocumentSymbolSnapshot([a, b], TextLineMap.Build(Text));
	}

	private static int From(string marker) => Text.IndexOf(marker, StringComparison.Ordinal);

	private static int End(string marker) => From(marker) + marker.Length;

	private static DocumentSymbol Symbol(string name, int start, int end) => new(name, DocumentSymbolKind.Function, TextRange.FromBounds(start, end));

	private static string[] Names(IReadOnlyList<StickyScrollHeader> headers) => [.. headers.Select(header => header.Symbol.Name)];

	[TestMethod]
	[DataRow(0, new string[0], DisplayName = "TheFirstLineIsInNoScope")]
	[DataRow(2, new[] { "A", "m" }, DisplayName = "InsideTwoNestedScopes")]
	[DataRow(3, new[] { "A", "m" }, DisplayName = "DeeperInTheSameScopes")]
	[DataRow(4, new[] { "A" }, DisplayName = "TheClosingLineOfAnInnerScopeIsCoveredByTheOuterHeader")]
	[DataRow(5, new[] { "A" }, DisplayName = "TheOuterScopeOutlastsTheInnerOne")]
	[DataRow(6, new string[0], DisplayName = "TheLineAfterAScopeLeavesIt")]
	public void Plan_FirstVisibleLineIndex_PinsTheScopesAroundIt(int firstVisibleLineIndex, string[] expected) =>
		Assert.AreSequenceEqual(expected, Names(StickyScrollPlanner.Plan(Snapshot(), firstVisibleLineIndex, maxLines: 5)));

	[TestMethod]
	public void Plan_ScopeHeaderUnderThePinnedOnes_IsPinnedToo()
	{
		// The header of m is the first visible line, but A's pinned header covers it, so m's header is pinned as well.
		IReadOnlyList<StickyScrollHeader> headers = StickyScrollPlanner.Plan(Snapshot(), firstVisibleLineIndex: 1, maxLines: 5);
		Assert.AreSequenceEqual(["A", "m"], Names(headers));
	}

	[TestMethod]
	public void Plan_NextScopeStartingRightBelowThePinnedHeaders_IsLeftVisibleInsteadOfPinned()
	{
		// Lines: 0 "class A", 1 "  m1", 2 "  x", 3 "  m2", 4 "  y", 5 "end".
		const string text = "class A\n  m1\n  x\n  m2\n  y\nend\n";

		DocumentSymbol m1 = Symbol("m1", text.IndexOf("  m1", StringComparison.Ordinal), text.IndexOf("  x", StringComparison.Ordinal) + 3);
		DocumentSymbol m2 = Symbol("m2", text.IndexOf("  m2", StringComparison.Ordinal), text.IndexOf("  y", StringComparison.Ordinal) + 3);

		var a = new DocumentSymbol("A", DocumentSymbolKind.Class, TextRange.FromBounds(0, text.Length - 1)) { Children = [m1, m2] };
		var snapshot = new DocumentSymbolSnapshot([a], TextLineMap.Build(text));

		// One pinned header covers line 2, so line 3 is the first visible one and the header of m2 on it needs no pin.
		Assert.AreSequenceEqual(["A"], Names(StickyScrollPlanner.Plan(snapshot, firstVisibleLineIndex: 2, maxLines: 5)));
	}

	[TestMethod]
	public void Plan_Headers_CarryTheirLineAndText()
	{
		IReadOnlyList<StickyScrollHeader> headers = StickyScrollPlanner.Plan(Snapshot(), firstVisibleLineIndex: 3, maxLines: 5);

		Assert.AreEqual(0, headers[0].LineIndex);
		Assert.AreEqual("class A", headers[0].Text);
		Assert.AreEqual(1, headers[1].LineIndex);
		Assert.AreEqual("  method m", headers[1].Text);
	}

	[TestMethod]
	public void Plan_MoreScopesThanTheLimit_KeepsTheOutermost() =>
		Assert.AreSequenceEqual(["A"], Names(StickyScrollPlanner.Plan(Snapshot(), firstVisibleLineIndex: 3, maxLines: 1)));

	[TestMethod]
	public void Plan_ScopesStartingOnOneLine_PinTheLineOnceForTheOuterScope()
	{
		DocumentSymbol inner = Symbol("inner", 10, 34);
		DocumentSymbol outer = new("outer", DocumentSymbolKind.Function, TextRange.FromBounds(0, 35)) { Children = [inner] };

		var snapshot = new DocumentSymbolSnapshot([outer], TextLineMap.Build("class A { class B {\n  x\n  y\n  z\n}} \n"));

		Assert.AreSequenceEqual(["outer"], Names(StickyScrollPlanner.Plan(snapshot, firstVisibleLineIndex: 1, maxLines: 5)));
	}

	[TestMethod]
	public void Plan_ScopeEndingAtTheStartOfTheNextLine_DoesNotPinItsHeaderOverThatLine()
	{
		var scope = new DocumentSymbol("s", DocumentSymbolKind.Function, TextRange.FromBounds(0, 4));
		var snapshot = new DocumentSymbolSnapshot([scope], TextLineMap.Build("a\nb\nc\n"));

		// The range [0..4) ends at the start of the line "c".
		Assert.IsEmpty(StickyScrollPlanner.Plan(snapshot, firstVisibleLineIndex: 2, maxLines: 5));
	}

	[TestMethod]
	public void Plan_FirstVisibleLineIndexPastTheText_IsClamped() =>
		Assert.IsEmpty(StickyScrollPlanner.Plan(DocumentSymbolSnapshot.Empty, firstVisibleLineIndex: 99, maxLines: 5));

	[TestMethod]
	public void Plan_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StickyScrollPlanner.Plan(Snapshot(), -1, 5));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StickyScrollPlanner.Plan(Snapshot(), 0, 0));
	}
}
