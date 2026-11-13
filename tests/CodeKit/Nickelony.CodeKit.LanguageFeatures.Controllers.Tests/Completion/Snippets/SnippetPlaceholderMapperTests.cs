using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies how the placeholders of an expanded snippet follow a rewrite of its text.</summary>
[TestClass]
public sealed class SnippetPlaceholderMapperTests
{
	[TestMethod]
	public void Map_SameText_ReturnsTheSameList()
	{
		IReadOnlyList<SnippetPlaceholder> placeholders = [new SnippetPlaceholder(1, new TextRange(2, 1), null)];
		Assert.AreSame(placeholders, SnippetPlaceholderMapper.Map(placeholders, "f(a)", "f(a)"));
	}

	[TestMethod]
	public void Map_TextInsertedBeforeThePlaceholders_MovesThem()
	{
		Assert.AreSequenceEqual(
			[new TextRange(11, 1), new TextRange(14, 1)],
			[.. Map("rep(s, n)", "string.rep(s, n)", new TextRange(4, 1), new TextRange(7, 1)).Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void Map_TextInsertedBetweenThePlaceholders_MovesOnlyTheLaterOne()
	{
		Assert.AreSequenceEqual(
			[new TextRange(4, 1), new TextRange(9, 1)],
			[.. Map("rep(s, n)", "rep(s,__ n)", new TextRange(4, 1), new TextRange(7, 1)).Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void Map_TextInsertedAtTheStartOfAPlaceholder_StaysOutsideIt() =>
		Assert.AreEqual(new TextRange(4, 1), Map("f(a)", "f(__a)", new TextRange(2, 1))[0].Range);

	[TestMethod]
	public void Map_TextInsertedAtTheEndOfAPlaceholder_StaysOutsideIt() =>
		Assert.AreEqual(new TextRange(2, 1), Map("f(a)", "f(a__)", new TextRange(2, 1))[0].Range);

	[TestMethod]
	public void Map_TextOfAPlaceholderRewritten_KeepsItsEdgesAroundTheNewText() =>
		Assert.AreEqual(new TextRange(4, 3), Map("foo(abc)", "foo(xyz)", new TextRange(4, 3))[0].Range);

	[TestMethod]
	public void Map_EmptyPlaceholderAtAnInsertion_LiesBehindTheInsertedText() =>
		Assert.AreEqual(new TextRange(4, 0), Map("f()", "f(__)", new TextRange(2, 0))[0].Range);

	[TestMethod]
	public void Map_KeepsTheIndexAndTheChoicesOfEachPlaceholder()
	{
		SnippetPlaceholder mapped = SnippetPlaceholderMapper.Map(
			[new SnippetPlaceholder(3, new TextRange(2, 1), ["a", "b"])],
			"f(a)",
			"xf(a)"
		)[0];

		Assert.AreEqual(3, mapped.Index);
		Assert.AreSequenceEqual(["a", "b"], [.. mapped.Choices!]);
	}

	[TestMethod]
	public void Map_PlaceholderOutsideTheOldText_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SnippetPlaceholderMapper.Map([new SnippetPlaceholder(1, new TextRange(2, 5), null)], "f(a)", "xf(a)"));

	[TestMethod]
	public void Map_NullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => SnippetPlaceholderMapper.Map(null!, "a", "b"));
		Assert.ThrowsExactly<ArgumentNullException>(() => SnippetPlaceholderMapper.Map([], null!, "b"));
		Assert.ThrowsExactly<ArgumentNullException>(() => SnippetPlaceholderMapper.Map([], "a", null!));
	}

	private static IReadOnlyList<SnippetPlaceholder> Map(string oldText, string newText, params TextRange[] ranges) =>
		SnippetPlaceholderMapper.Map([.. ranges.Select(static (range, index) => new SnippetPlaceholder(index + 1, range, null))], oldText, newText);
}
