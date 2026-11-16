using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Writes a file of an icon target through an atomic replace, creating its folder first.</summary>
internal static class TargetFileWriter
{
	/// <summary>Writes the bytes so that the file holds the old content or the complete new content.</summary>
	/// <param name="path">The file.</param>
	/// <param name="content">The new content.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <param name="mode">Whether the file must exist or may be created.</param>
	/// <exception cref="IOException">The file could not be written.</exception>
	/// <exception cref="UnauthorizedAccessException">The account may not write there.</exception>
	/// <exception cref="OperationCanceledException">The token canceled the write before the file changed.</exception>
	internal static async Task WriteAsync(
		string path,
		ReadOnlyMemory<byte> content,
		CancellationToken cancellationToken,
		AtomicWriteMode mode = AtomicWriteMode.ReplaceOrCreate
	)
	{
		if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
			_ = Directory.CreateDirectory(directory);

		AtomicWriteResult result = await new AtomicFileWriter()
			.WriteAsync(destinationPath: path, content, options: new AtomicWriteOptions { Mode = mode }, cancellationToken)
			.ConfigureAwait(false);

		// A token that was canceled after the file changed does not fail a write that completed, because the file holds the new content.
		if (result.Outcome == AtomicWriteOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		if (result.Outcome != AtomicWriteOutcome.Written)
			throw new IOException($"The file '{path}' was not written ({result.Outcome}).", result.Exception);
	}
}
