using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes one file or folder that a host creates, renames or deletes.</summary>
/// <param name="Uri">
/// The URI of the file or folder that is created or deleted, or the URI a rename starts from. A server's filter selects
/// an entry by this URI, so a rename is reported when the old URI matches.
/// </param>
/// <param name="IsFolder">
/// Whether the entry is a folder, which the <c>matches</c> member of a server's filter distinguishes from a file.
/// </param>
/// <param name="NewUri">The URI a rename ends at, or <see langword="null"/> for a creation or a deletion.</param>
public sealed record FileOperationDescriptor(DocumentUri Uri, bool IsFolder = false, DocumentUri? NewUri = null);
