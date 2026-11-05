using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A document reader that answers the snapshots a test puts in <see cref="Snapshots"/>, as the store does for the documents it tracks.
/// </summary>
internal sealed class StubDocumentReader : IDocumentReader
{
	internal Dictionary<string, DocumentSnapshot> Snapshots { get; } = new(StringComparer.Ordinal);

	public DocumentStoreOptions Options { get; } = new() { PathComparison = LocalPathComparisonPolicy.CaseSensitive };

	public bool TryGetSnapshot(string? filePath, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
	{
		snapshot = null;
		return filePath is not null && Snapshots.TryGetValue(filePath, out snapshot);
	}

	public IReadOnlyList<DocumentSnapshot> GetSnapshots() => [.. Snapshots.Values];

	public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderDirectory(string? directoryPath) => throw new NotSupportedException();
}
