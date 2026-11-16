using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Creates a local directory and the missing directories above it.</summary>
/// <remarks>
/// A directory that already exists reports <see cref="FileDirectoryCreationOutcome.AlreadyExists"/>,
/// because the requested end state holds. A path that exists as a file fails instead of succeeding silently.
/// </remarks>
internal static class DirectoryCreator
{
	internal static Task<FileDirectoryCreationResult> CreateAsync(string path, CancellationToken cancellationToken)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			// A file is not a directory that already exists: Directory.CreateDirectory would throw an IOException of its own, and the
			// failure code names the cause.
			if (File.Exists(path))
			{
				return Task.FromResult(
					new FileDirectoryCreationResult(
						FileDirectoryCreationOutcome.CreateFailed,
						new DocumentOperationFailure(DocumentOperationFailureCodes.NotDirectory, "The path exists as a file.")
					)
				);
			}

			if (Directory.Exists(path))
				return Task.FromResult(new FileDirectoryCreationResult(FileDirectoryCreationOutcome.AlreadyExists));

			cancellationToken.ThrowIfCancellationRequested();
			Directory.CreateDirectory(path);

			return Task.FromResult(new FileDirectoryCreationResult(FileDirectoryCreationOutcome.Created));
		}
		catch (OperationCanceledException)
		{
			return Task.FromResult(new FileDirectoryCreationResult(FileDirectoryCreationOutcome.Canceled));
		}
		catch (UnauthorizedAccessException exception)
		{
			return Task.FromResult(
				new FileDirectoryCreationResult(
					FileDirectoryCreationOutcome.CreateFailed,
					new DocumentOperationFailure(DocumentOperationFailureCodes.AccessDenied, exception.Message, exception)
				)
			);
		}
		catch (Exception exception)
		{
			return Task.FromResult(
				new FileDirectoryCreationResult(
					FileDirectoryCreationOutcome.CreateFailed,
					new DocumentOperationFailure(DocumentOperationFailureCodes.CreateDirectoryFailed, exception.Message, exception)
				)
			);
		}
	}
}
