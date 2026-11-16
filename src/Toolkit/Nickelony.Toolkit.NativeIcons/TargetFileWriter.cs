using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Writes a file of an icon target through an atomic replace, creating its folder first.</summary>
internal static class TargetFileWriter
{
	/// <summary>Writes the bytes so that the file holds the old content or the complete new content.</summary>
	/// <exception cref="IOException">The file could not be written.</exception>
	/// <exception cref="UnauthorizedAccessException">The account may not write there.</exception>
	/// <exception cref="OperationCanceledException">The token canceled the write.</exception>
	internal static async Task WriteAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
	{
		if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
			_ = Directory.CreateDirectory(directory);

		AtomicWriteResult result = await new AtomicFileWriter()
			.WriteAsync(destinationPath: path, content, cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		cancellationToken.ThrowIfCancellationRequested();

		if (result.Outcome != AtomicWriteOutcome.Written)
			throw new IOException($"The file '{path}' was not written ({result.Outcome}).", result.Exception);
	}
}
