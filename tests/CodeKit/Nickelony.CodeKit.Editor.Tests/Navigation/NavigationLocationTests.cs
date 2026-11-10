using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationLocationTests
{
	private static readonly DocumentUriComparer s_caseSensitive = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive }.Comparer;
	private static readonly DocumentUriComparer s_caseInsensitive = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive }.Comparer;

	private static DocumentUri FileUri(string fileName) => TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), fileName));

	private static NavigationLocation CreateLocation(DocumentUri documentUri, int caretOffset) =>
		new(documentUri, caretOffset, Selection: new TextRange(caretOffset, 0), PreferredDocumentLine: null);

	[TestMethod]
	public void IsEquivalentTo_DefaultComparer_IgnoresPreferredDocumentLine()
	{
		var first = new NavigationLocation(DocumentUri: TestDocumentUris.Of("Path.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 2);
		var second = new NavigationLocation(DocumentUri: TestDocumentUris.Of("Path.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 9);
		var other = new NavigationLocation(DocumentUri: TestDocumentUris.Of("Other.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 9);

		Assert.IsTrue(first.IsEquivalentTo(second));
		Assert.IsFalse(first.IsEquivalentTo(other));
	}

	[TestMethod]
	public void IsEquivalentTo_FollowsTheComparerOnPathCase()
	{
		NavigationLocation first = CreateLocation(FileUri("Path.lua"), 5);
		NavigationLocation second = CreateLocation(FileUri("path.lua"), 5);

		Assert.IsFalse(first.IsEquivalentTo(second, s_caseSensitive));
		Assert.IsTrue(first.IsEquivalentTo(second, s_caseInsensitive));
	}

	[TestMethod]
	public void IsEquivalentTo_ComparesCaretAndSelection()
	{
		var location = new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: null);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 6, Selection: new TextRange(5, 3), PreferredDocumentLine: null)
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(4, 3), PreferredDocumentLine: null)
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(5, 4), PreferredDocumentLine: null)
			)
		);

		Assert.IsTrue(
			location.IsEquivalentTo(
				new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 42)
			)
		);
	}

	[TestMethod]
	public void Equals_IgnoresPreferredDocumentLine()
	{
		// Equality is the navigation identity; the preferred line is scroll restoration state carried
		// alongside it. Untitled documents carry a null file path.
		var first = new NavigationLocation(DocumentUri: null, CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 1);
		var second = new NavigationLocation(DocumentUri: null, CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: 2);

		Assert.IsTrue(first.Equals(second));
		Assert.IsTrue(first == second);
		Assert.IsTrue(first.IsEquivalentTo(second));
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DistinguishesIdentityFields()
	{
		var location = new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: null);

		Assert.IsFalse(
			location.Equals(new NavigationLocation(DocumentUri: TestDocumentUris.Of("b.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: null))
		);

		Assert.IsFalse(
			location.Equals(new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 6, Selection: new TextRange(5, 3), PreferredDocumentLine: null))
		);

		Assert.IsFalse(
			location.Equals(new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(4, 3), PreferredDocumentLine: null))
		);

		Assert.IsFalse(
			location.Equals(new NavigationLocation(DocumentUri: TestDocumentUris.Of("a.lua"), CaretOffset: 5, Selection: new TextRange(5, 4), PreferredDocumentLine: null))
		);
	}

	[TestMethod]
	public void Equals_UsesTheDefaultComparerAndAnUntitledDocumentIsCaseSensitive()
	{
		// Hosts with their own identity policy compare with IsEquivalentTo instead.
		var first = new NavigationLocation(DocumentUri: TestDocumentUris.Of("Path.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: null);
		var second = new NavigationLocation(DocumentUri: TestDocumentUris.Of("path.lua"), CaretOffset: 5, Selection: new TextRange(5, 3), PreferredDocumentLine: null);

		Assert.IsFalse(first.Equals(second));
		Assert.IsTrue(first.Equals(first with { PreferredDocumentLine = 4 }));
	}
}
