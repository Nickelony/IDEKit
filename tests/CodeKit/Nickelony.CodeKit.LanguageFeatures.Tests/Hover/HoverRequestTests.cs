using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class HoverRequestTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Request_StoresSnapshotAndOffset()
	{
		var request = new HoverRequest(DocumentUri, "local value", 6);

		Assert.AreEqual("local value", request.DocumentText);
		Assert.AreEqual(6, request.HoveredOffset);
	}

	[TestMethod]
	public void Request_OffsetAtTextLength_IsAccepted()
	{
		var request = new HoverRequest(DocumentUri, "abc", 3);
		Assert.AreEqual(3, request.HoveredOffset);
	}

	[TestMethod]
	public void Request_NegativeOffset_Throws() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HoverRequest(DocumentUri, "abc", -1));

	[TestMethod]
	public void Request_OffsetBeyondTextLength_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HoverRequest(DocumentUri, "abc", 4));

	[TestMethod]
	public void Request_NullDocumentText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new HoverRequest(DocumentUri, null!, 0));

	[TestMethod]
	public void Request_Equality_ComparesAllComponents()
	{
		var request = new HoverRequest(DocumentUri, "local value", 6);

		Assert.AreEqual(request, new HoverRequest(DocumentUri, "local value", 6));
		Assert.AreNotEqual(request, new HoverRequest(DocumentUri, "local value", 5));
		Assert.AreNotEqual(request, new HoverRequest(DocumentUri, "other value", 6));
	}
}
