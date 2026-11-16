using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class LinkedEditingTests
{
	[TestMethod]
	public void LinkedEditingRanges_StoreACopyOfTheRanges_AndTheWordPattern()
	{
		List<TextRange> ranges = [new TextRange(1, 3), new TextRange(8, 3)];

		var linked = new LinkedEditingRanges(ranges, "[a-z]+");

		ranges.Clear();

		Assert.HasCount(2, linked.Ranges);
		Assert.AreEqual(new TextRange(8, 3), linked.Ranges[1]);
		Assert.AreEqual("[a-z]+", linked.WordPattern);
	}

	[TestMethod]
	public void LinkedEditingRanges_ABlankWordPatternReadsAsNone()
	{
		Assert.IsNull(new LinkedEditingRanges([]).WordPattern);
		Assert.IsNull(new LinkedEditingRanges([], " ").WordPattern);
	}

	[TestMethod]
	public void LinkedEditingRanges_RejectAMissingList() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LinkedEditingRanges(null!));

	[TestMethod]
	public void Request_RejectsAMissingArgumentAndACaretBeyondTheText()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.xml");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LinkedEditingRangeRequest(null!, "text", 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new LinkedEditingRangeRequest(documentUri, null!, 0));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LinkedEditingRangeRequest(documentUri, "text", -1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new LinkedEditingRangeRequest(documentUri, "text", 5));

		var request = new LinkedEditingRangeRequest(documentUri, "text", 4);

		Assert.AreEqual(4, request.CaretOffset);
		Assert.AreEqual(request, new LinkedEditingRangeRequest(documentUri, "text", 4));
	}
}
