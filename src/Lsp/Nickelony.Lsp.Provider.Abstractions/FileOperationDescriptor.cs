using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions;

/// <summary>Describes one file or folder that a host creates, renames or deletes.</summary>
/// <param name="DocumentUri">
/// The URI of the file or folder that is created or deleted, or the URI a rename starts from. A server's filter selects
/// an entry by this URI, so a rename is reported when the old URI matches.
/// </param>
/// <param name="IsFolder">
/// Whether the entry is a folder, which the <c>matches</c> member of a server's filter distinguishes from a file.
/// </param>
/// <param name="NewDocumentUri">
/// The URI a rename ends at, or <see langword="null"/> for a creation or a deletion.
/// </param>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
public sealed record FileOperationDescriptor(DocumentUri DocumentUri, bool IsFolder = false, DocumentUri? NewDocumentUri = null);
