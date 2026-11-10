namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ServerDocumentUriTests
{
	[TestMethod]
	public void TryGetFile_WithAFileUri_ReturnsTheDocumentWithItsNormalizedPath()
	{
		string path = TestPaths.Script("a.test");

		bool found = ServerDocumentUri.TryGetFile(FileUriConversion.FromPath(path), FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri);

		Assert.IsTrue(found);
		Assert.AreEqual(path, documentUri!.LocalPath);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1")]
	[DataRow("git:/repo/a.test?ref=main")]
	[DataRow("not a uri")]
	[DataRow("")]
	[DataRow(null)]
	public void TryGetFile_WithATextThatNamesNoFile_ReturnsFalse(string? text)
	{
		Assert.IsFalse(ServerDocumentUri.TryGetFile(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri));
		Assert.IsNull(documentUri);
	}

	[TestMethod]
	public void TryGetFile_WithARemoteAuthority_FollowsThePolicy()
	{
		const string uri = "file://server/share/a.test";

		Assert.IsFalse(ServerDocumentUri.TryGetFile(uri, FileUriAuthorityPolicy.LocalOnly, out _));
		Assert.AreEqual(OperatingSystem.IsWindows(), ServerDocumentUri.TryGetFile(uri, FileUriAuthorityPolicy.AllowRemote, out _));
	}
}
