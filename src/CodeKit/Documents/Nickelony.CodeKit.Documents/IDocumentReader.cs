using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Provides read access to tracked documents.</summary>
/// <remarks>
/// Consumers that only inspect document state can depend on this interface
/// instead of the full <see cref="IDocumentStore"/>. Snapshot lookups are point-in-time and do not wait
/// for in-flight operations. A <see langword="null"/> URI, and a blank or unnormalizable folder path, is invalid input,
/// which a lookup reports as not tracked instead of throwing.
/// A host consumes this interface, and <see cref="DocumentStore"/> is its one implementation. Members added after 1.0
/// arrive as default interface members, so a test fake or a decorator keeps compiling.
/// </remarks>
public interface IDocumentReader
{
	/// <summary>The document store options the document identities are resolved with.</summary>
	/// <remarks>
	/// Consumers that track the same documents, such as a reload coordinator, should use this value so a customized
	/// identity policy cannot drift between the store and its consumers.
	/// </remarks>
	DocumentStoreOptions Options { get; }

	/// <summary>Returns the snapshots of every tracked document, whatever its folder or volume.</summary>
	/// <returns>The tracked snapshots ordered by URI under the identity policy; otherwise, an empty list.</returns>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The list is a point-in-time copy, so a document that opens or closes afterwards is not in it. A host that sweeps
	/// the documents no view shows, such as to close them after a batch edit, reads this list, because the view
	/// coordinator lists only the documents a view shows.
	/// </remarks>
	IReadOnlyList<DocumentSnapshot> GetSnapshots();

	/// <summary>Returns the tracked document snapshots at or below a folder.</summary>
	/// <param name="folderPath">
	/// The folder path to inspect; a <see langword="null"/>, blank, or unnormalizable path returns an empty list.
	/// </param>
	/// <returns>
	/// The tracked snapshots at or below the folder ordered by URI under the identity policy; otherwise, an empty list.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// A document tracked at the exact folder path is included, matching the subtree operations: a folder rename
	/// or delete reaches it too. A document that has no file, such as an untitled one, lies under no folder.
	/// </remarks>
	IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath);

	/// <summary>Returns the current snapshot of the document at a URI, when the store tracks one there.</summary>
	/// <param name="documentUri">
	/// The URI to look up; a <see langword="null"/> URI, or one the store does not track,
	/// reports <see langword="false"/>.
	/// </param>
	/// <param name="snapshot">The current snapshot when the URI is tracked; otherwise, <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> and the current snapshot
	/// when the URI is tracked; otherwise, <see langword="false"/> and <see langword="null"/>.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot);

	/// <summary>Returns the current snapshot of a document, wherever a rename or a save-as took it.</summary>
	/// <param name="documentKey">The key of the document.</param>
	/// <param name="snapshot">The current snapshot when the store tracks the document; otherwise, <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the store tracks the document; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot);
}
