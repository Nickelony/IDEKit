using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// A document reader that answers the snapshots a test puts in <see cref="Snapshots"/>, as the store
/// does for the documents it tracks.
/// </summary>
internal sealed class StubDocumentReader : IDocumentReader
{
	internal Dictionary<DocumentUri, DocumentSnapshot> Snapshots { get; }

	public DocumentStoreOptions Options { get; } =
		new() { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive } };

	public StubDocumentReader() => Snapshots = new Dictionary<DocumentUri, DocumentSnapshot>(Options.IdentityPolicy.Comparer);

	public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
	{
		snapshot = null;
		return documentUri is not null && Snapshots.TryGetValue(documentUri, out snapshot);
	}

	public bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
		throw new NotSupportedException();

	public IReadOnlyList<DocumentSnapshot> GetSnapshots() => [.. Snapshots.Values];

	public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath) => throw new NotSupportedException();
}
