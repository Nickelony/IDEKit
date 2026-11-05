using System.Text;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>
/// The production <see cref="ISidecarFileSystem"/> implementation, backed by <see cref="File"/>,
/// <see cref="Directory"/> and <see cref="AtomicFileWriter"/>.
/// </summary>
internal sealed class SidecarFileSystem : ISidecarFileSystem
{
	// UTF-8 without a byte-order mark, so the bytes are identical on every platform.
	private static readonly UTF8Encoding s_encoding = new(encoderShouldEmitUTF8Identifier: false);

	private readonly AtomicFileWriter _writer = new();

	internal static SidecarFileSystem Default { get; } = new();

	public bool FileExists(string path) => File.Exists(path);

	public bool DirectoryExists(string path) => Directory.Exists(path);

	// The sidecar contract is synchronous. The writer awaits with ConfigureAwait(false) throughout, so blocking on it from a thread that
	// owns a synchronization context cannot deadlock.
	public AtomicWriteResult WriteAllText(string path, string contents) =>
		_writer.WriteAsync(path, s_encoding.GetBytes(contents)).GetAwaiter().GetResult();

	public void Delete(string path) => File.Delete(path);

	public void Move(string sourcePath, string destinationPath) => File.Move(sourcePath, destinationPath, overwrite: true);

	public bool SharesVolume(string firstPath, string secondPath)
	{
		return LocalPathComparisonPolicy.ForCurrentPlatform.Comparer.Equals(
			Path.GetPathRoot(Path.GetFullPath(firstPath)),
			Path.GetPathRoot(Path.GetFullPath(secondPath))
		);
	}

	public string[] ReadAllLines(string path) => File.ReadAllLines(path);
}
