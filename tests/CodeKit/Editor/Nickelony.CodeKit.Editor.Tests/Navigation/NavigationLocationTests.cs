using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationLocationTests
{
	private static readonly DocumentIdentityPolicy s_caseSensitive = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive };
	private static readonly DocumentIdentityPolicy s_caseInsensitive = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

	private static DocumentUri FileUri(string fileName) => TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), fileName));

	private static NavigationLocation CreateLocation(DocumentUri documentUri, int caretOffset) =>
		new(documentUri, caretOffset, Selection: new TextRange(caretOffset, 0), PreferredLineNumber: null);

	[TestMethod]
	public void Constructor_WithoutAPreferredLineNumber_HasNone()
	{
		var shortForm = new NavigationLocation(TestDocumentUris.Of("Path.lua"), 5, new TextRange(5, 3));
		var longForm = new NavigationLocation(TestDocumentUris.Of("Path.lua"), 5, new TextRange(5, 3), PreferredLineNumber: null);

		Assert.IsNull(shortForm.PreferredLineNumber);
		Assert.AreEqual(longForm, shortForm);
		Assert.AreEqual(7, new NavigationLocation(TestDocumentUris.Of("Path.lua"), 5, new TextRange(5, 3), 7).PreferredLineNumber);
	}

	[TestMethod]
	public void IsEquivalentTo_IgnoresPreferredLineNumber()
	{
		var first = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Path.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredLineNumber: 2
		);

		var second = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Path.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredLineNumber: 9
		);

		var other = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("Other.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredLineNumber: 9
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
		DocumentIdentityPolicy identityPolicy = s_caseSensitive;

		var location = new NavigationLocation(
			DocumentUri: TestDocumentUris.Of("a.lua"),
			CaretOffset: 5,
			Selection: new TextRange(5, 3),
			PreferredLineNumber: null
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 6,
					Selection: new TextRange(5, 3),
					PreferredLineNumber: null
				),

				identityPolicy
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(4, 3),
					PreferredLineNumber: null
				),

				identityPolicy
			)
		);

		Assert.IsFalse(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 4),
					PreferredLineNumber: null
				),

				identityPolicy
			)
		);

		Assert.IsTrue(
			location.IsEquivalentTo(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 3),
					PreferredLineNumber: 42
				),

				identityPolicy
			)
		);
	}

	[TestMethod]
	public void IsEquivalentTo_WithoutAPolicy_Throws()
	{
		NavigationLocation location = CreateLocation(FileUri("a.lua"), 5);
		Assert.ThrowsExactly<ArgumentNullException>(() => location.IsEquivalentTo(location, identityPolicy: null!));
	}

	[TestMethod]
	public void Equals_IgnoresPreferredLineNumber()
	{
		// Equality is the navigation identity; the preferred line is scroll restoration state carried
		// alongside it. Untitled documents carry a null file path.
		var first = new NavigationLocation(DocumentUri: null, CaretOffset: 5, Selection: new TextRange(5, 3), PreferredLineNumber: 1);
		var second = new NavigationLocation(DocumentUri: null, CaretOffset: 5, Selection: new TextRange(5, 3), PreferredLineNumber: 2);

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
			PreferredLineNumber: null
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("b.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 3),
					PreferredLineNumber: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 6,
					Selection: new TextRange(5, 3),
					PreferredLineNumber: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(4, 3),
					PreferredLineNumber: null
				)
			)
		);

		Assert.IsFalse(
			location.Equals(
				new NavigationLocation(
					DocumentUri: TestDocumentUris.Of("a.lua"),
					CaretOffset: 5,
					Selection: new TextRange(5, 4),
					PreferredLineNumber: null
				)
			)
		);
	}

	[TestMethod]
	public void Equals_ComparesTheUriByValue_SoAPolicyThatFoldsCaseNeedsIsEquivalentTo()
	{
		NavigationLocation first = CreateLocation(FileUri("Path.lua"), 5);
		NavigationLocation sameSpelling = CreateLocation(FileUri("Path.lua"), 5) with { PreferredLineNumber = 4 };
		NavigationLocation caseVariant = CreateLocation(FileUri("path.lua"), 5);

		Assert.IsFalse(ReferenceEquals(first.DocumentUri, sameSpelling.DocumentUri));
		Assert.IsTrue(first.Equals(sameSpelling));
		Assert.AreEqual(first.GetHashCode(), sameSpelling.GetHashCode());
		Assert.IsFalse(first.Equals(caseVariant));
		Assert.IsTrue(first.IsEquivalentTo(caseVariant, s_caseInsensitive));
	}
}
