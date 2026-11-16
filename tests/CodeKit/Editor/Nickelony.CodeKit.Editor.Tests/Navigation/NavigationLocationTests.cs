using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationLocationTests
{
	private static readonly DocumentIdentityPolicy s_caseSensitive = new() { FileDefault = LocalPathComparisonPolicy.CaseSensitive };
	private static readonly DocumentIdentityPolicy s_caseInsensitive = new() { FileDefault = LocalPathComparisonPolicy.CaseInsensitive };

	private static DocumentUri FileUri(string fileName) => TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), fileName));

	private static NavigationLocation CreateLocation(DocumentUri documentUri, int caretOffset) =>
		new(documentUri, caretOffset, Selection: new TextRange(caretOffset, 0), PreferredDocumentLine: null);

	[TestMethod]
	public void IsEquivalentTo_IgnoresPreferredDocumentLine()
	{
		var first = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Path.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 2
		);

		var second = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Path.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 9
		);

		var other = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Other.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: 9
		);

		Assert.IsTrue(first.IsEquivalentTo(second, s_caseSensitive));
		Assert.IsFalse(first.IsEquivalentTo(other, s_caseSensitive));
	}

	[TestMethod]
	public void IsEquivalentTo_FollowsThePolicyOnPathCase()
	{
		NavigationLocation first = CreateLocation(FileUri("Path.lua"), 5);
		NavigationLocation second = CreateLocation(FileUri("path.lua"), 5);

		Assert.IsFalse(first.IsEquivalentTo(second, s_caseSensitive));
		Assert.IsTrue(first.IsEquivalentTo(second, s_caseInsensitive));
	}

	[TestMethod]
	public void IsEquivalentTo_ComparesCaretAndSelection()
	{
		DocumentIdentityPolicy identity = s_caseSensitive;

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("a.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: null
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 6,
					Selection: new TextRange(5, 3),
					PreferredDocumentLine: null
				),

				identity
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(4, 3),
					PreferredDocumentLine: null
				),

				identity
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 4),
					PreferredDocumentLine: null
				),

				identity
			)
		);

		Assert.IsTrue(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 3),
					PreferredDocumentLine: 42
				),

				identity
			)
		);
	}

	[TestMethod]
	public void IsEquivalentTo_WithoutAPolicy_Throws()
	{
		NavigationLocation location = CreateLocation(FileUri("a.lua"), 5);
		Assert.ThrowsExactly<ArgumentNullException>(() => location.IsEquivalentTo(location, identity: null!));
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
		Assert.IsTrue(first.IsEquivalentTo(second, s_caseSensitive));
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DistinguishesIdentityFields()
	{
		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("a.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredDocumentLine: null
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("b.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 3),
					PreferredDocumentLine: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 6,
					Selection: new TextRange(5, 3),
					PreferredDocumentLine: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(4, 3),
					PreferredDocumentLine: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 4),
					PreferredDocumentLine: null
				)
			)
		);
	}

	[TestMethod]
	public void Equals_ComparesTheUriByValue_SoAPolicyThatFoldsCaseNeedsIsEquivalentTo()
	{
		NavigationLocation first = CreateLocation(FileUri("Path.lua"), 5);
		NavigationLocation sameSpelling = CreateLocation(FileUri("Path.lua"), 5) with { PreferredDocumentLine = 4 };
		NavigationLocation caseVariant = CreateLocation(FileUri("path.lua"), 5);

		Assert.IsFalse(ReferenceEquals(first.DocumentUri, sameSpelling.DocumentUri));
		Assert.IsTrue(first.Equals(sameSpelling));
		Assert.AreEqual(first.GetHashCode(), sameSpelling.GetHashCode());
		Assert.IsFalse(first.Equals(caseVariant));
		Assert.IsTrue(first.IsEquivalentTo(caseVariant, s_caseInsensitive));
	}
}
