using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers the mapping of a watched file change kind to the kind that the protocol names.</summary>
[TestClass]
public sealed class ProtocolFileChangeConversionTests
{
	[TestMethod]
	[DataRow(FileChangeKind.Created, FileChangeType.Created)]
	[DataRow(FileChangeKind.Changed, FileChangeType.Changed)]
	[DataRow(FileChangeKind.Deleted, FileChangeType.Deleted)]
	public void ToProtocol_MapsEachKindToItsProtocolCounterpart(FileChangeKind kind, FileChangeType expected) =>
		Assert.AreEqual(expected, ProtocolFileChangeConversion.ToProtocol(kind));

	[TestMethod]
	public void ToProtocol_ForAnUndefinedKind_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProtocolFileChangeConversion.ToProtocol((FileChangeKind)99));

	[TestMethod]
	public void ToProtocol_ForTheRenamedKind_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProtocolFileChangeConversion.ToProtocol(FileChangeKind.Renamed));

	[TestMethod]
	public void SplitRenames_ReplacesARenameWithTheDeleteOfTheOldPathAndTheCreateOfTheNewPath()
	{
		FileChange kept = new("kept.ext", FileChangeKind.Changed);

		FileChange[] changes = [kept, new("new.ext", FileChangeKind.Renamed, "old.ext"), new("other.ext", FileChangeKind.Deleted)];

		Assert.AreSequenceEqual(
			[kept, new FileChange("old.ext", FileChangeKind.Deleted), new FileChange("new.ext", FileChangeKind.Created), new FileChange("other.ext", FileChangeKind.Deleted)],
			[.. ProtocolFileChangeConversion.SplitRenames(changes)]
		);
	}

	[TestMethod]
	public void SplitRenames_ForARenameWithoutAnOldPath_KeepsOnlyTheCreate()
	{
		Assert.AreSequenceEqual(
			[new FileChange("new.ext", FileChangeKind.Created)],
			[.. ProtocolFileChangeConversion.SplitRenames([new FileChange("new.ext", FileChangeKind.Renamed)])]
		);
	}
}
