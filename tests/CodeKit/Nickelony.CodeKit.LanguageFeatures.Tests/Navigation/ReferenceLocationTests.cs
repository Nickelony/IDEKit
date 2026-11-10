using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class ReferenceLocationTests
{
	[TestMethod]
	public void Constructor_StoresDocumentUriAndRange()
	{
		var range = new TextPositionRange(new TextPosition(2, 3), new TextPosition(2, 11));
		var location = new ReferenceLocation(TestDocumentUris.Of("scripts/objects.lua"), range);

		Assert.AreEqual(TestDocumentUris.Of("scripts/objects.lua").ToString(), location.DocumentUri.ToString());
		Assert.AreEqual(range, location.Range);
	}

	[TestMethod]
	public void Constructor_ReversedRange_IsStoredAsSupplied()
	{
		var range = new TextPositionRange(new TextPosition(2, 11), new TextPosition(2, 3));
		var location = new ReferenceLocation(TestDocumentUris.Of("scripts/objects.lua"), range);

		Assert.AreEqual(range, location.Range);
	}

	[TestMethod]
	public void Constructor_NullDocumentUri_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new ReferenceLocation(null!, default));

	[TestMethod]
	public void Equals_SameValues_AreEqual()
	{
		var range = new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 8));
		var first = new ReferenceLocation(TestDocumentUris.Of("doc.lua"), range);
		var second = new ReferenceLocation(TestDocumentUris.Of("doc.lua"), range);

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_DifferentDocumentUri_AreNotEqual()
	{
		var range = new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 8));
		Assert.AreNotEqual(new ReferenceLocation(TestDocumentUris.Of("a.lua"), range), new ReferenceLocation(TestDocumentUris.Of("b.lua"), range));
	}
}
