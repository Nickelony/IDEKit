using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the creator of untitled documents directly: the name it picks, the document it tracks and the stop.
/// </summary>
[TestClass]
public sealed class UntitledDocumentCreatorTests
{
	private static readonly TextFileFormat s_crlfFormat = new(TextEncoding.Utf8, HasBom: true, LineTerminatorStyle.CrLf);

	private static readonly DocumentOpenOptions s_options = DocumentOpenOptions.Default with
	{
		NoBomEncodings = [TextEncoding.Utf16LittleEndian, TextEncoding.Utf8],
		NewFileFormat = s_crlfFormat,
	};

	[TestMethod]
	public void Create_TracksACleanDocumentWithTheTextTheFormatAndTheCandidatesOfTheOptions()
	{
		var host = new StoreCollaboratorsTestHost();

		DocumentOpenResult result = host.Untitled.Create("text", s_options);

		Assert.AreEqual(DocumentOpenOutcome.Opened, result.Outcome);

		DocumentSnapshot snapshot = result.Snapshot!;

		Assert.AreEqual("untitled:Untitled-1", snapshot.DocumentUri.ToString());
		Assert.AreEqual("Untitled-1", snapshot.DisplayName);
		Assert.AreEqual("text", snapshot.Content);
		Assert.AreEqual(s_crlfFormat, snapshot.FileFormat);
		Assert.AreEqual(FileStamp.Missing, snapshot.OnDiskStamp);
		Assert.IsFalse(snapshot.IsDirty);

		LogicalDocument tracked =
			host.Locked(tracker => tracker.TryGetDocument(snapshot.DocumentUri, out LogicalDocument? document) ? document : null)
			?? throw new AssertFailedException("The document was not tracked.");

		Assert.AreEqual(snapshot.DocumentKey, tracked.DocumentKey);
		Assert.AreSequenceEqual([TextEncoding.Utf16LittleEndian, TextEncoding.Utf8], [.. tracked.NoBomEncodings]);
	}

	[TestMethod]
	public void Create_TakesTheLowestNumberNoTrackedDocumentHolds()
	{
		var host = new StoreCollaboratorsTestHost();

		host.AddUntitledDocument("Untitled-1");
		host.AddUntitledDocument("Untitled-3");

		DocumentSnapshot second = host.Untitled.Create("", s_options).Snapshot!;
		DocumentSnapshot fourth = host.Untitled.Create("", s_options).Snapshot!;

		Assert.AreEqual("untitled:Untitled-2", second.DocumentUri.ToString());
		Assert.AreEqual("untitled:Untitled-4", fourth.DocumentUri.ToString());
	}

	[TestMethod]
	public void Create_IgnoresAFileDocumentWhoseNameIsAnUntitledName()
	{
		var host = new StoreCollaboratorsTestHost();

		host.AddDocument("Untitled-1");

		DocumentSnapshot untitled = host.Untitled.Create("", s_options).Snapshot!;

		Assert.AreEqual("untitled:Untitled-1", untitled.DocumentUri.ToString());
		Assert.HasCount(2, host.Locked(tracker => tracker.Documents.ToList()));
	}

	[TestMethod]
	public void Create_AfterTheStopBegan_ThrowsObjectDisposedAndTracksNothing()
	{
		var host = new StoreCollaboratorsTestHost();
		host.Stop();

		Assert.ThrowsExactly<ObjectDisposedException>(() => host.Untitled.Create("text", s_options));
		Assert.IsEmpty(host.Locked(tracker => tracker.Documents.ToList()));
	}
}
