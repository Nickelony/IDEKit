namespace Nickelony.Lsp.Provider;

/// <summary>Describes the initial state for a tracked document created by a <see cref="MirroredDocumentTracker"/>.</summary>
internal readonly record struct TrackedDocumentDescriptor(
	string FilePath,
	string Uri,
	string Content,
	int Version,
	bool IsOpen,
	int OpenLeaseCount,
	int RequestLeaseCount,
	long LastAccessStamp,
	string? DocumentId = null,
	long? HostVersion = null
);
