using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class PublicationGateTests
{
	private static readonly string s_path = Path.Combine(Path.GetTempPath(), "PublicationGateTests", "a.lua");
	private static readonly DocumentKey s_key = new(Guid.NewGuid());

	[TestMethod]
	public void Acknowledges_AResultWhoseIdentityHoldsAnotherInstanceOfTheSameUri_IsTheInFlightPublication()
	{
		var gate = new PublicationGate();

		DocumentRequestIdentity published = new(s_key, DocumentUri.FromLocalPath(s_path), Version: 3);
		DocumentRequestIdentity echoed = new(s_key, DocumentUri.FromLocalPath(s_path), Version: 3);

		gate.Record(new DocumentReplaceRequest(published, "text", default(TextFileFormat)));

		Assert.AreNotSame(published.DocumentUri, echoed.DocumentUri);
		Assert.IsTrue(gate.Acknowledges(new DocumentMutationResult(DocumentMutationOutcome.StaleDocument, echoed, Snapshot: null), applied: false));
	}

	[TestMethod]
	public void Acknowledges_AResultForAnotherDocument_IsNotTheInFlightPublication()
	{
		var gate = new PublicationGate();
		gate.Record(new DocumentReplaceRequest(new DocumentRequestIdentity(s_key, DocumentUri.FromLocalPath(s_path), Version: 3), "text", default(TextFileFormat)));

		DocumentRequestIdentity other = new(s_key, DocumentUri.FromLocalPath(Path.Combine(Path.GetDirectoryName(s_path)!, "b.lua")), Version: 3);

		Assert.IsFalse(gate.Acknowledges(new DocumentMutationResult(DocumentMutationOutcome.StaleDocument, other, Snapshot: null), applied: false));
	}
}
