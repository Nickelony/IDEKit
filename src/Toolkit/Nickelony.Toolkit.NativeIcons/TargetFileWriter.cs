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
	/// <param name="writer">The writer to publish with, or <see langword="null"/> for one on the local file system.</param>
	/// <exception cref="IOException">The file could not be written, or whether it was is not known.</exception>
	/// <exception cref="UnauthorizedAccessException">The account may not write there.</exception>
	/// <exception cref="OperationCanceledException">The token canceled the write before the file changed.</exception>
	internal static async Task WriteAsync(
		string path,
		ReadOnlyMemory<byte> content,
		CancellationToken cancellationToken,
		AtomicWriteMode mode = AtomicWriteMode.ReplaceOrCreate,
		AtomicFileWriter? writer = null
	)
	{
		if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
			_ = Directory.CreateDirectory(directory);

		AtomicWriteResult result = await (writer ?? new AtomicFileWriter())
			.WriteAsync(destinationPath: path, content, options: new AtomicWriteOptions { Mode = mode }, cancellationToken)
			.ConfigureAwait(false);

		// A token that was canceled after the file changed does not fail a write that completed, because the file holds the new content.
		result.ThrowIfNotWritten(path, cancellationToken);
	}
}
