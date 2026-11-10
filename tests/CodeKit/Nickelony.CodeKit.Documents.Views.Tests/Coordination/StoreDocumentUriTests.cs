using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class StoreDocumentUriTests
{
	[TestMethod]
	public void FromDocumentId_AndToDocumentId_RoundTripThePathOfAFile()
	{
		string documentId = Path.Combine(Path.GetTempPath(), "views", "a.lua");

		DocumentUri documentUri = StoreDocumentUri.FromDocumentId(documentId);

		Assert.IsTrue(documentUri.IsFile);
		Assert.AreEqual(documentId, StoreDocumentUri.ToDocumentId(documentUri));
	}

	[TestMethod]
	public void ToDocumentId_ForADocumentThatIsNoFile_IsTheTextOfTheUri()
	{
		DocumentUri untitled = DocumentUri.Untitled("Untitled-1");
		Assert.AreEqual("untitled:Untitled-1", StoreDocumentUri.ToDocumentId(untitled));
	}
}
