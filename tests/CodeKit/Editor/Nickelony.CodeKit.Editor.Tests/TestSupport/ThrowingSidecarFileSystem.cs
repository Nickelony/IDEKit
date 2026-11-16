using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// A sidecar file-operations double that delegates to the real file system and fails one operation on demand,
/// so <see cref="SidecarLineFile"/>'s failure mapping is pinned without a platform-specific file-system failure.
/// </summary>
internal sealed class ThrowingSidecarFileSystem : ISidecarFileSystem
{
	private readonly ISidecarFileSystem _inner = SidecarFileSystem.Default;

	/// <summary>
	/// The outcome that <see cref="WriteAllText"/> reports without writing, with an <see cref="IOException"/>
	/// that carries <see cref="WriteFailureMessage"/>; <see langword="null"/> writes normally.
	/// </summary>
	internal AtomicWriteOutcome? WriteOutcome { get; set; }

	/// <summary>The message of the <see cref="IOException"/> that the reported write outcome carries.</summary>
	internal string WriteFailureMessage { get; set; } = "The write failed.";

	/// <summary>
	/// The staged file that the reported write outcome names, as a writer
	/// that kept it would; <see langword="null"/> names none.
	/// </summary>
	internal string? WriteStagedFilePath { get; set; }

	/// <summary>
	/// The message of the <see cref="IOException"/> that <see cref="ReadAllLines"/> throws instead of reading the file;
	/// <see langword="null"/> reads normally.
	/// </summary>
	internal string? ReadFailureMessage { get; set; }

	public bool FileExists(string path) => _inner.FileExists(path);

	public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

	/// <summary>
	/// The mutating operations in call order, each as the name of its member, so a test can tell a move from a write
	/// and a delete.
	/// </summary>
	internal List<string> Operations { get; } = [];

	public AtomicWriteResult WriteAllText(string path, string contents)
	{
		Operations.Add(nameof(WriteAllText));

		return WriteOutcome is { } outcome
			? new AtomicWriteResult(outcome, new IOException(WriteFailureMessage), WriteStagedFilePath)
			: _inner.WriteAllText(path, contents);
	}

	/// <summary>
	/// The message of the <see cref="IOException"/> that <see cref="Delete"/> throws instead of deleting the file;
	/// <see langword="null"/> deletes normally.
	/// </summary>
	internal string? DeleteFailureMessage { get; set; }

	public void Delete(string path)
	{
		Operations.Add(nameof(Delete));

		if (DeleteFailureMessage is not null)
			throw new IOException(DeleteFailureMessage);

		_inner.Delete(path);
	}

	/// <summary>
	/// The message of the <see cref="IOException"/> that <see cref="Move"/> throws instead of moving the file;
	/// <see langword="null"/> moves normally.
	/// </summary>
	internal string? MoveFailureMessage { get; set; }

	public void Move(string sourcePath, string destinationPath)
	{
		Operations.Add(nameof(Move));

		if (MoveFailureMessage is not null)
			throw new IOException(MoveFailureMessage);

		_inner.Move(sourcePath, destinationPath);
	}

	/// <summary>What <see cref="SharesVolume"/> answers; <see langword="null"/> asks the real file system.</summary>
	internal bool? SameVolume { get; set; }

	public bool SharesVolume(string firstPath, string secondPath) => SameVolume ?? _inner.SharesVolume(firstPath, secondPath);

	public string[] ReadAllLines(string path) =>
		ReadFailureMessage is not null ? throw new IOException(ReadFailureMessage) : _inner.ReadAllLines(path);
}
