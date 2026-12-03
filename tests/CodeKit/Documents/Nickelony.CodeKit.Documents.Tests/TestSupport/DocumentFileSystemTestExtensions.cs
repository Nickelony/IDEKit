using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Moves with the identity policy of the platform, for the tests that do not care which spellings are one document.
/// </summary>
internal static class DocumentFileSystemTestExtensions
{
	/// <summary>The policy of the platform, with no declared volume.</summary>
	internal static DocumentIdentityPolicy PlatformIdentityPolicy { get; } = new();

	internal static Task<FileMoveResult> MoveAsync(
		this IDocumentFileSystem fileSystem,
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		CancellationToken cancellationToken = default
	)
	{
		return fileSystem.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identityPolicy: PlatformIdentityPolicy, cancellationToken);
	}

	internal static Task<FileMoveResult> MoveDirectoryAsync(
		this IDocumentFileSystem fileSystem,
		string sourcePath,
		string destinationPath,
		CancellationToken cancellationToken = default
	)
	{
		return fileSystem.MoveDirectoryAsync(sourcePath, destinationPath, identityPolicy: PlatformIdentityPolicy, cancellationToken);
	}
}
