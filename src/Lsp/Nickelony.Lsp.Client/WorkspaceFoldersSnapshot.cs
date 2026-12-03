using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>The workspace folders of a client at one version.</summary>
/// <param name="Version">
/// The version of the set, which is <c>0</c> for the folders the client was created with and grows
/// by one for every folder that joins or leaves.
/// </param>
/// <param name="RootFolderPaths">The normalized root folder paths, in the order the folders joined.</param>
/// <param name="Folders">The workspace folders advertised to the server, one per path in the same order.</param>
/// <remarks>
/// The snapshot is immutable, so a reader that holds one sees a consistent set while the client moves on to the next.
/// Two snapshots are equal only when they are the same instance, because the lists compare by reference;
/// compare <paramref name="Version"/> to learn whether the set changed.
/// </remarks>
public sealed record WorkspaceFoldersSnapshot(long Version, IReadOnlyList<string> RootFolderPaths, IReadOnlyList<WorkspaceFolder> Folders);
