using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// A sidecar file-operations double that delegates to the real file system and fails one operation on demand, so <see cref="SidecarLineFile"/>'s
/// failure mapping is pinned without a platform-specific file-system failure.
/// </summary>
internal sealed class ThrowingSidecarFileSystem : ISidecarFileSystem
{
	private readonly ISidecarFileSystem _inner = SidecarFileSystem.Default;

	/// <summary>
	/// The outcome that <see cref="WriteAllText"/> reports without writing, with an <see cref="IOException"/> that carries
	/// <see cref="WriteFailureMessage"/>; <see langword="null"/> writes normally.
	/// </summary>
	internal AtomicWriteOutcome? WriteOutcome { get; set; }

	/// <summary>The message of the <see cref="IOException"/> that the reported write outcome carries.</summary>
	internal string WriteFailureMessage { get; set; } = "The write failed.";

	/// <summary>
	/// The message of the <see cref="IOException"/> that <see cref="ReadAllLines"/> throws instead of reading the file;
	/// <see langword="null"/> reads normally.
	/// </summary>
	internal string? ReadFailureMessage { get; set; }

	public bool FileExists(string path) => _inner.FileExists(path);

	public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

	public AtomicWriteResult WriteAllText(string path, string contents) =>
		WriteOutcome is { } outcome ? new AtomicWriteResult(outcome, new IOException(WriteFailureMessage)) : _inner.WriteAllText(path, contents);

	/// <summary>
	/// The message of the <see cref="IOException"/> that <see cref="Delete"/> throws instead of deleting the file; <see langword="null"/> deletes
	/// normally.
	/// </summary>
	internal string? DeleteFailureMessage { get; set; }

	public void Delete(string path)
	{
		if (DeleteFailureMessage is not null)
			throw new IOException(DeleteFailureMessage);

		_inner.Delete(path);
	}

	public string[] ReadAllLines(string path) =>
		ReadFailureMessage is not null ? throw new IOException(ReadFailureMessage) : _inner.ReadAllLines(path);
}
