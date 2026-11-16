using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentLinkTests
{
	[TestMethod]
	public void Constructor_StoresTheRangeAndTheTarget()
	{
		DocumentUri target = TestDocumentUris.Of("scripts/util.lua");
		var link = new DocumentLink(new TextRange(4, 8), target);

		Assert.AreEqual(new TextRange(4, 8), link.Range);
		Assert.AreSame(target, link.Target);
		Assert.IsNull(link.Tooltip);
		Assert.IsNull(link.Data);
	}

	[TestMethod]
	public void Constructor_WithoutATarget_LeavesItToTheResolver() => Assert.IsNull(new DocumentLink(new TextRange(0, 1)).Target);

	[TestMethod]
	public void Constructor_AnEmptyRange_Throws() => Assert.ThrowsExactly<ArgumentException>(() => _ = new DocumentLink(new TextRange(3, 0)));

	[TestMethod]
	[DataRow("  Open util  ", "Open util")]
	[DataRow("   ", null)]
	[DataRow("", null)]
	[DataRow(null, null)]
	public void Tooltip_IsTrimmedAndABlankOneIsAbsent(string? tooltip, string? expected) =>
		Assert.AreEqual(expected, new DocumentLink(new TextRange(0, 1)) { Tooltip = tooltip }.Tooltip);

	[TestMethod]
	public void Instances_UseReferenceEquality()
	{
		var first = new DocumentLink(new TextRange(0, 1));
		var second = new DocumentLink(new TextRange(0, 1));

		Assert.AreNotEqual(first, second);
	}

	[TestMethod]
	public void Request_RejectsAMissingArgument()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentLinkRequest(null!, "text"));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentLinkRequest(documentUri, null!));
		Assert.AreEqual("text", new DocumentLinkRequest(documentUri, "text").DocumentText);
	}
}
